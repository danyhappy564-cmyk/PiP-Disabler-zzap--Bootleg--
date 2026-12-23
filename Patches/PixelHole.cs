#pragma warning disable P5017 // arrays passed to the game in this file are only read (SetTriangles, SetPixels32)
using System;
using System.Collections.Generic;
using EFT.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;

namespace PiPDisabler
{
    /// <summary>
    /// Experimental "pixel hole" (2.8.5): the scope body is hidden inside the lens circle on screen,
    /// per pixel, instead of cutting its meshes. Nothing is cut, so zoom (EFT stretches the weapon),
    /// restarts and recoil need no re-cut and the hole edge is the lens circle itself.
    ///
    /// EFT renders the main camera deferred. A command buffer at BeforeGBuffer draws the weapon parts
    /// that cover the lens (with their own materials, deferred pass) and then a disk over the lens
    /// circle that only writes depth = far plane (no colour). The normal G-buffer pass runs after it:
    /// inside the circle the world now passes the depth test and overwrites the scope body, outside
    /// it the body stays in front. The world's depth stays its own, so lighting, fog and smoke are
    /// unchanged. Those parts are set to ShadowsOnly meanwhile (not drawn twice, still cast shadows).
    /// Off by default: depends on render details that can only be checked in game (see README).
    /// </summary>
    internal static class PixelHole
    {
        private const int RimSegments = 128;
        // Disk depth in normalised device coordinates (OpenGL style): exactly the far plane, the same depth
        // a pixel has where nothing was drawn. 2.8.6 used 0.999995 (~5-7 km at far 10000), which is in
        // front of the sky dome (TOD puts it at ~0.95 × far): the sky failed its depth test inside the
        // lens and the scope's inside showed when aiming at the sky (2.8.8). The disk is drawn with
        // identity matrices, so the value reaches the GPU exactly (no round trip through the camera
        // matrices that could push it past the far plane and clip it).
        private const float DiskNdcZ = 1f;

        private static OpticSight _os;
        private static Transform _scopeRoot, _weaponRoot;
        private static Vector3 _planeLocal, _normalLocal;
        private static float _holeR;
        private static Camera _cam;
        private static CommandBuffer _cb;
        private static Material _depthMat;
        // Black G-buffer surface for the circle (2.8.9): albedo, specular and emission 0, drawn after the
        // depth reset with the far depth. Without it the G-buffer inside the circle kept the scope body:
        // where no world geometry covers it (sky) the body was lit and the sky, which EFT blends on top,
        // let it show through faintly. -1 = no usable shader (only the depth reset is drawn).
        private static Material _blackMat;
        private static int _blackPass = -1;
        private static string _blackShader = "none";
        private static Mesh _disk;
        private static readonly Vector3[] _diskVerts = new Vector3[RimSegments + 1];
        private static readonly List<Renderer> _candidates = new List<Renderer>(64);
        private static readonly HashSet<Renderer> _lodHidden = new HashSet<Renderer>();
        private static readonly Dictionary<Renderer, ShadowCastingMode> _moved = new Dictionary<Renderer, ShadowCastingMode>();
        private static readonly Dictionary<Material, int> _deferredPass = new Dictionary<Material, int>();
        private static readonly List<Material> _mats = new List<Material>(4);
        private static bool _failedThisSession;
        private static bool _loggedFrame;
        private static int _frameNo;
        private static string _handSetup = "";
        // Last recorded frame, for the debug log: lens radius on screen (px), depth of the lens centre and of its
        // nearest edge point in front of the camera (m), frames drawn and frames given up since TryBegin.
        internal static float LastLensPx, LastLensDepth, LastEdgeDepth;
        internal static int DrawnFrames, SkippedFrames;

        // Own arms, gloves and watch ("Pixel Hole Hides Hands"): hidden inside the lens circle like the scope
        // body. They are taken out of the normal pass with forceRenderingOff and drawn by our buffer instead
        // (not ShadowsOnly: EFT turns the first-person arms' shadows off, ShadowsOnly would add them), and
        // kept skinned meanwhile with updateWhenOffscreen. 3.8.1: before, they were moved to a layer the main
        // camera does not render; that also took them out of the lights' culling masks (raid: 409 lights
        // light the arms' layer 8, no hidden layer more than 2), so the layer now stays as it is. The arms
        // drawn by the buffer were almost black outside the lens for a second reason too: see NonBackgroundMat.
        private struct HandState
        {
            public bool Offscreen;
            public bool ForceOff;
        }
        private static readonly List<Renderer> _hands = new List<Renderer>(8);
        private static readonly Dictionary<Renderer, HandState> _handsMoved = new Dictionary<Renderer, HandState>();
        private static readonly System.Reflection.PropertyInfo WatchesField = HarmonyLib.AccessTools.Property(typeof(EFT.PlayerBody), "_watches");

        internal static bool Enabled => Settings.PixelHoleMode != null && Settings.PixelHoleMode.Value && !_failedThisSession;
        internal static bool Active => _os != null;

        /// <summary>Start hiding the body inside the lens for this scope. False → use the mesh cut.</summary>
        internal static bool TryBegin(OpticSight os)
        {
            End();
            if (!Enabled || os == null) return false;
            try
            {
                var cam = Helpers.GetMainCamera();
                if (cam == null) return false;
                if (cam.actualRenderingPath != RenderingPath.DeferredShading)
                {
                    Fail($"main camera renders {cam.actualRenderingPath}, not deferred");
                    return false;
                }
                var scopeRoot = ScopeHierarchy.FindScopeRoot(os.transform);
                if (!scopeRoot) return false;
                var activeMode = MeshSurgeryManager.ResolveActiveModeFor(os, scopeRoot);
                if (!activeMode) activeMode = os.transform;
                if (!ScopeHierarchy.TryGetPlane(os, scopeRoot, activeMode, out var planePoint, out var planeNormal, out _))
                    return false;
                planePoint += planeNormal * PerScopeMeshSurgerySettings.GetPlane1OffsetMeters();
                float lensR = LensTransparency.GetEyepieceLensRadius(scopeRoot);
                if (lensR <= 0.003f || lensR >= 0.05f)
                {
                    PiPDisablerPlugin.LogSource.LogInfo($"[PixelHole] Eyepiece lens radius {lensR * 1000f:F1}mm not usable — mesh cut used");
                    return false;
                }
                if (!EnsureResources()) return false;

                _scopeRoot = scopeRoot;
                _weaponRoot = MeshSurgeryManager.FindWeaponTransform(scopeRoot);
                _planeLocal = scopeRoot.InverseTransformPoint(planePoint);
                _normalLocal = scopeRoot.InverseTransformDirection(planeNormal);
                // Same edge as the automatic cut at the lens plane (0.97 × lens radius × width).
                _holeR = lensR * 0.97f * Mathf.Clamp(PerScopeMeshSurgerySettings.GetCutWidthMultiplierRaw(), 0.5f, 1.5f);

                _candidates.Clear();
                foreach (var mf in ScopeHierarchy.FindTargetMeshFilters(scopeRoot, activeMode))
                {
                    var r = mf != null ? mf.GetComponent<Renderer>() : null;
                    if (r != null && !Spt50.Il2.Is<SkinnedMeshRenderer>(r)) _candidates.Add(r);
                }
                foreach (var skin in ScopeHierarchy.FindWeaponSkins(scopeRoot)) _candidates.Add(skin);
                _lodHidden.Clear();
                if (_weaponRoot != null)
                    foreach (var g in _weaponRoot.GetComponentsInChildren<LODGroup>(true))
                    {
                        var lods = g.GetLODs();
                        for (int i = 1; i < lods.Length; i++)
                            foreach (var lr in lods[i].renderers) if (lr != null) _lodHidden.Add(lr);
                    }
                CollectHands(cam);

                _cb = new CommandBuffer { name = "PiPDisabler PixelHole" };
                cam.AddCommandBuffer(CameraEvent.BeforeGBuffer, _cb);
                _cam = cam;
                _os = os;
                _loggedFrame = false;
                _frameNo = 0;
                MeshSurgeryManager.DisableScopeExtras(scopeRoot);
                MeshSurgeryManager.EnsureRenderHook();
                PiPDisablerPlugin.LogSource.LogInfo(
                    $"[PixelHole] On for '{os.name}': lens r={lensR * 1000f:F1}mm, hole r={_holeR * 1000f:F1}mm, {_candidates.Count} weapon parts and {_hands.Count} hand parts checked per frame{(_hands.Count > 0 ? " (hands taken out of the normal pass while they cover the lens)" : "")}, camera far={cam.farClipPlane:F0}m (projection far {ProjectionFar(cam)}){OtherBuffers(cam)}");
                return true;
            }
            catch (Exception ex)
            {
                Fail("start failed: " + ex.Message);
                End();
                return false;
            }
        }

        // Far distance actually in the projection matrix (EFT may set its own matrix).
        private static string ProjectionFar(Camera c)
        {
            var m = c.projectionMatrix;
            float d = m.m22 + 1f;
            return Mathf.Abs(d) < 1e-7f ? "infinite" : (m.m23 / d).ToString("F0") + "m";
        }

        // Other command buffers around the G-buffer pass (for diagnosing raid-only differences).
        private static string OtherBuffers(Camera c)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var ev in new[] { CameraEvent.BeforeGBuffer, CameraEvent.AfterGBuffer })
                foreach (var b in c.GetCommandBuffers(ev))
                    if (b != _cb) sb.Append(sb.Length == 0 ? "; other buffers: " : ", ").Append(ev).Append('=').Append(b.name);
            return sb.ToString();
        }

        internal static void End()
        {
            if (_cb != null)
            {
                try { if (_cam != null) _cam.RemoveCommandBuffer(CameraEvent.BeforeGBuffer, _cb); } catch { }
                try { _cb.Release(); } catch { }
                _cb = null;
            }
            foreach (var kv in _moved)
                if (kv.Key != null)
                    try { kv.Key.shadowCastingMode = kv.Value; } catch { }
            _moved.Clear();
            RestoreHands();
            ReleaseBaked();
            if (_os != null)
            {
                if (_weaponRoot != null) MeshSurgeryManager.RestoreScopeExtras(_weaponRoot);
                PiPDisablerPlugin.DebugLogInfo("[PixelHole] Off");
            }
            _os = null;
            _scopeRoot = null;
            _weaponRoot = null;
            _cam = null;
            _candidates.Clear();
            _hands.Clear();
            _lodHidden.Clear();
        }

        /// <summary>Own arms/gloves (all skin LODs, lower LODs left out) and watch, when the option is on.</summary>
        private static void CollectHands(Camera cam)
        {
            _hands.Clear();
            _handSetup = "";
            if (Settings.PixelHoleHidesHands == null || !Settings.PixelHoleHidesHands.Value) return;
            var player = Helpers.GetLocalPlayer();
            var body = player != null ? player.PlayerBody : null;
            if (body == null) return;
            if (body.BodySkins.TryGetValue(EFT.EBodyModelPart.Hands, out var skin) && skin != null)
            {
                var g = skin.GetComponentInChildren<LODGroup>(true);
                if (g == null) g = skin.GetComponentInParent<LODGroup>();
                var sb = new System.Text.StringBuilder();
                sb.Append($"player={player.GetIl2CppType().Name} skin='{skin.name}' ");
                if (g != null)
                {
                    var lods = g.GetLODs();
                    sb.Append($"lodGroup='{g.name}' levels={lods.Length} lodEnabled={g.enabled}");
                    for (int i = 0; i < lods.Length; i++)
                    {
                        sb.Append($" L{i}=[");
                        foreach (var lr in lods[i].renderers) if (lr != null) sb.Append(lr.name).Append(' ');
                        sb.Append(']');
                    }
                    for (int i = 1; i < lods.Length; i++)
                        foreach (var lr in lods[i].renderers) if (lr != null) _lodHidden.Add(lr);
                }
                else sb.Append("lodGroup=none");
                _handSetup = sb.ToString();
                foreach (var r in skin.GetRenderers())
                    if (r != null && !_hands.Contains(r)) _hands.Add(r);
            }
            else _handSetup = $"player={player.GetIl2CppType().Name} no Hands skin";
            if (WatchesField != null && Spt50.Il2.Is<Component>(WatchesField.GetValue(body), out var watch) && watch != null)
                foreach (var r in watch.GetComponentsInChildren<Renderer>(true))
                    if (r != null && !_hands.Contains(r)) _hands.Add(r);
        }

        private static Mesh MeshOf(Renderer r)
        {
            if (Spt50.Il2.Is<SkinnedMeshRenderer>(r, out var s)) return s.sharedMesh;
            var mf = r.GetComponent<MeshFilter>();
            return mf != null ? mf.sharedMesh : null;
        }

        // A hand part is hidden when at least one of its materials has a deferred pass (we redraw those in that
        // pass). 3.8.1: was "all materials" — the USEC/BEAR arms carry the watch glass (EFT/Glass, forward only)
        // as a third sub-mesh, so the whole arm was never hidden. Forward-only sub-meshes (that glass) are not
        // drawn while the arm is hidden; a part with no deferred material at all is left as it is.
        private static bool AnyDeferred(Renderer r, Mesh mesh)
        {
            OpticCompat.SharedMaterials(r, _mats);
            int subs = Mathf.Min(_mats.Count, mesh.subMeshCount);
            for (int i = 0; i < subs; i++)
                if (_mats[i] != null && DeferredPass(_mats[i]) >= 0) return true;
            return false;
        }

        private static void RestoreHand(Renderer r)
        {
            if (r == null || !_handsMoved.TryGetValue(r, out var st)) return;
            try
            {
                r.forceRenderingOff = st.ForceOff;
                if (Spt50.Il2.Is<SkinnedMeshRenderer>(r, out var s)) s.updateWhenOffscreen = st.Offscreen;
            }
            catch { }
            _handsMoved.Remove(r);
        }

        private static void RestoreHands()
        {
            foreach (var kv in _handsMoved)
                if (kv.Key != null)
                    try
                    {
                        kv.Key.forceRenderingOff = kv.Value.ForceOff;
                        if (Spt50.Il2.Is<SkinnedMeshRenderer>(kv.Key, out var s)) s.updateWhenOffscreen = kv.Value.Offscreen;
                    }
                    catch { }
            _handsMoved.Clear();
        }

        /// <summary>Main camera, before culling (weapon as on screen): choose parts, record the buffer.</summary>
        internal static void OnPreCullMain(Camera c)
        {
            if (_os == null || _cb == null) return;
            if (c != _cam || _scopeRoot == null || _os == null)
            {
                End();
                return;
            }
            try { Record(c); }
            catch (Exception ex)
            {
                Fail("frame failed: " + ex.Message);
                End();
            }
        }

        /// <summary>Centre of the lens in the world while the hole is running (the camera is centred on it).</summary>
        internal static bool TryGetLensCentre(Camera c, out Vector3 centre)
        {
            centre = default;
            if (_os == null || _cb == null || c != _cam || _scopeRoot == null) return false;
            centre = _scopeRoot.TransformPoint(_planeLocal);
            return true;
        }

        private static void Record(Camera c)
        {
            _cb.Clear();
            Vector3 p = _scopeRoot.TransformPoint(_planeLocal);
            Vector3 n = _scopeRoot.TransformDirection(_normalLocal).normalized;
            Vector3 camPos = c.transform.position;
            Vector3 fwd = c.transform.forward;
            float lensDepth = Vector3.Dot(p - camPos, fwd);
            LastLensDepth = lensDepth;
            float near = c.nearClipPlane;
            if (lensDepth <= near)
            {
                SkippedFrames++;
                RestoreMoved();
                return; // lens not in front of the camera (aim animation): nothing to hide
            }

            // Lens circle (on the lens plane) on screen. The disk is given straight in device coordinates
            // with depth fixed at the far plane, drawn with identity matrices: it no longer
            // depends on the camera's far distance (2.8.6: at far=10000m in raid the old disk placed at
            // 0.9995 × far did not land on screen and the hole stayed black — the scope's inside showed).
            Vector3 u = Vector3.Cross(n, Mathf.Abs(Vector3.Dot(n, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(n, u);
            Matrix4x4 projection = c.projectionMatrix, view = c.worldToCameraMatrix;
            var vp = new ScreenMap(projection * view, c.pixelRect, near);
            Vector2 sc = c.WorldToScreenPoint(p);
            JitterProbe.Hole(sc);
            float rPx = 0f, mapError = 0f;
            if (!vp.ToNdc(p, out _diskVerts[0])) { RestoreMoved(); return; }
            for (int k = 0; k < RimSegments; k++)
            {
                Vector3 q = p + (u * RimCos[k] + v * RimSin[k]) * _holeR;
                float edgeDepth = Vector3.Dot(q - camPos, fwd);
                if (k == 0 || edgeDepth < LastEdgeDepth) LastEdgeDepth = edgeDepth;
                if (edgeDepth <= near || !vp.ToNdc(q, out _diskVerts[k + 1]))
                {
                    SkippedFrames++;
                    RestoreMoved();
                    return;
                }
                vp.ToScreen(q, out float qx, out float qy);
                float ex = qx - sc.x, ey = qy - sc.y;
                rPx = Math.Max(rPx, (float)Math.Sqrt(ex * ex + ey * ey));
                if (!_loggedFrame)
                {
                    Vector3 sq = c.WorldToScreenPoint(q);
                    mapError = Math.Max(mapError, Math.Max(Math.Abs(sq.x - qx), Math.Abs(sq.y - qy)));
                }
            }
#if SPT5
            // the array is handed to the engine as it is; a managed one would be copied into a new engine array every frame
            _diskEngineVerts ??= new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(_diskVerts.Length);
            for (int k = 0; k < _diskVerts.Length; k++) _diskEngineVerts[k] = _diskVerts[k];
            _disk.vertices = _diskEngineVerts;
#else
            _disk.vertices = _diskVerts;
#endif
            _disk.RecalculateBounds();
            LastLensPx = rPx;
            JitterProbe.Lens(rPx);
            DrawnFrames++;

            // Parts whose screen box touches the lens circle are drawn by us (then hidden inside it).
            float reach = rPx * 1.05f + 4f;
            int drawn = 0, forwardOnly = 0, moved = 0;
            foreach (var r in _candidates)
            {
                bool use = r != null && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy &&
                           !_lodHidden.Contains(r) && !LodLock.IsNotDrawn(r) && Touches(vp, r.bounds, sc, reach);
                if (!use)
                {
                    if (r != null && _moved.TryGetValue(r, out var old)) { r.shadowCastingMode = old; _moved.Remove(r); }
                    continue;
                }
                var mesh = MeshOf(r);
                if (mesh == null) continue;
                if (!_moved.ContainsKey(r))
                {
                    _moved[r] = r.shadowCastingMode;
                    r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                }
                moved++;
                var mats = _mats;
                OpticCompat.SharedMaterials(r, mats);
                int subs = Mathf.Min(mats.Count, mesh.subMeshCount);
                for (int i = 0; i < subs; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    int pass = DeferredPass(m);
                    if (pass < 0) { forwardOnly++; continue; } // transparent/forward-only part: hidden while it covers the lens
                    _cb.DrawRenderer(r, m, i, pass);
                    drawn++;
                }
            }
            int hands = 0;
            bool hideHands = Settings.PixelHoleHidesHands != null && Settings.PixelHoleHidesHands.Value;
            foreach (var r in _hands)
            {
                bool use = hideHands && r != null && r.enabled && (!r.forceRenderingOff || _handsMoved.ContainsKey(r)) && r.gameObject.activeInHierarchy &&
                           !_lodHidden.Contains(r) && Touches(vp, r.bounds, sc, reach);
                var mesh = use ? MeshOf(r) : null;
                if (mesh == null || (!_handsMoved.ContainsKey(r) && !AnyDeferred(r, mesh)))
                {
                    RestoreHand(r);
                    continue;
                }
                if (!_handsMoved.ContainsKey(r))
                {
                    var smr = Spt50.Il2.As<SkinnedMeshRenderer>(r);
                    _handsMoved[r] = new HandState { Offscreen = smr != null && smr.updateWhenOffscreen, ForceOff = r.forceRenderingOff };
                    r.forceRenderingOff = true;
                    if (smr != null) smr.updateWhenOffscreen = true;
                }
                hands++;
                // A renderer with forceRenderingOff is not drawn by DrawRenderer either (3.8.1 test: the arms
                // vanished entirely), so the arms are baked in their current pose and drawn as a plain mesh,
                // with the renderer's own property block and its light-probe ambient.
                Mesh drawMesh = mesh;
                Matrix4x4 world = r.localToWorldMatrix;
                if (Spt50.Il2.Is<SkinnedMeshRenderer>(r, out var bake))
                {
                    if (!_baked.TryGetValue(r, out var bm) || bm == null)
                    {
                        bm = new Mesh { name = "PiPDisabler baked hand" };
                        bm.MarkDynamic();
                        _baked[r] = bm;
                    }
                    bake.BakeMesh(bm, true);
                    drawMesh = bm;
                    world = Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
                }
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(_mpb);
                SetAmbient(_mpb, r);
                OpticCompat.SharedMaterials(r, _mats);
                int subs = Mathf.Min(_mats.Count, drawMesh.subMeshCount);
                for (int i = 0; i < subs; i++)
                {
                    var m = _mats[i];
                    if (m == null) continue;
                    int pass = DeferredPass(m);
                    if (pass < 0) continue;
                    _cb.DrawMesh(drawMesh, world, m, i, pass, _mpb);
                    var mark = NonBackgroundMat();
                    if (mark != null) _cb.DrawMesh(drawMesh, world, mark, i, 0);
                    drawn++;
                }
            }
            // Disk vertices are device coordinates: draw with identity matrices (Unity still applies the
            // platform's Y flip / reversed depth on top), then give the G-buffer pass the camera's back.
            _cb.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
            _cb.DrawMesh(_disk, Matrix4x4.identity, _depthMat, 0, 0);
            if (_blackPass >= 0) _cb.DrawMesh(_disk, Matrix4x4.identity, _blackMat, 1, _blackPass);
            _cb.SetViewProjectionMatrices(view, projection);

            _frameNo++;
            if (_frameNo == 90 && _hands.Count > 0 && Settings.DebugLogging != null && Settings.DebugLogging.Value) LogHandDiag(c, sc, reach, rPx);
            if (!_loggedFrame)
            {
                _loggedFrame = true;
                PiPDisablerPlugin.LogSource.LogInfo(
                    $"[PixelHole] First frame: lens {rPx:F0}px on screen (own projection off by {mapError:F3}px), {moved} parts and {hands} hand parts cover it ({drawn} drawn by the mod, {forwardOnly} forward-only parts hidden while covering it), black surface shader: {_blackShader}");
            }
        }

        private static readonly Dictionary<Renderer, Mesh> _baked = new Dictionary<Renderer, Mesh>();
        private static MaterialPropertyBlock _mpb;
        private static readonly string[] ShNames = { "unity_SHAr", "unity_SHAg", "unity_SHAb", "unity_SHBr", "unity_SHBg", "unity_SHBb", "unity_SHC" };
        private static int[] _shIds;

        // Light-probe ambient for a mesh drawn outside the renderer (Unity's own SH → shader constants).
        private static void SetAmbient(MaterialPropertyBlock mpb, Renderer r)
        {
            if (r.lightProbeUsage == LightProbeUsage.Off) return;
            if (_shIds == null)
            {
                _shIds = new int[ShNames.Length];
                for (int i = 0; i < ShNames.Length; i++) _shIds[i] = Shader.PropertyToID(ShNames[i]);
            }
#if SPT5
            // No light-probe interpolation or ambient probe in this game build: the flat ambient colour stands in (DC term only).
            var ambient = RenderSettings.ambientLight;
            for (int c = 0; c < 3; c++)
            {
                mpb.SetVector(_shIds[c], new Vector4(0f, 0f, 0f, c == 0 ? ambient.r : c == 1 ? ambient.g : ambient.b));
                mpb.SetVector(_shIds[3 + c], new Vector4(0f, 0f, 0f, 0f));
            }
            mpb.SetVector(_shIds[6], new Vector4(0f, 0f, 0f, 1f));
#else
            Vector3 pos = r.probeAnchor != null ? r.probeAnchor.position : r.bounds.center;
            LightProbes.GetInterpolatedProbe(pos, r, out SphericalHarmonicsL2 sh);
            for (int c = 0; c < 3; c++)
            {
                mpb.SetVector(_shIds[c], new Vector4(sh[c, 3], sh[c, 1], sh[c, 2], sh[c, 0] - sh[c, 6]));
                mpb.SetVector(_shIds[3 + c], new Vector4(sh[c, 4], sh[c, 5], sh[c, 6] * 3f, sh[c, 7]));
            }
            mpb.SetVector(_shIds[6], new Vector4(sh[0, 8], sh[1, 8], sh[2, 8], 1f));
#endif
        }

        // Unity's deferred lights only light pixels whose stencil has the "non background" bit (128), which
        // the engine sets for objects in its own G-buffer pass but not for meshes a command buffer draws: the
        // redrawn arms got only their ambient and came out almost black (3.8.1). This writes that bit where
        // the arms are visible (no colour, no depth).
        private static Material _nonBgMat;
        private static bool _nonBgTried;
        private static Material NonBackgroundMat()
        {
            if (_nonBgMat != null || _nonBgTried) return _nonBgMat;
            _nonBgTried = true;
            var sh = Shader.Find("UI/Default");
            if (sh == null) return null;
            _nonBgMat = new Material(sh) { name = "PiPDisabler hand stencil", hideFlags = HideFlags.HideAndDontSave };
            _nonBgMat.SetFloat("_Stencil", 128f);
            _nonBgMat.SetFloat("_StencilComp", (float)CompareFunction.Always);
            _nonBgMat.SetFloat("_StencilOp", (float)StencilOp.Replace);
            _nonBgMat.SetFloat("_StencilWriteMask", 128f);
            _nonBgMat.SetFloat("_StencilReadMask", 255f);
            _nonBgMat.SetFloat("_ColorMask", 0f);
            _nonBgMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
            _nonBgMat.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            _nonBgMat.SetInt("_ZWrite", 0);
            return _nonBgMat;
        }

        private static void ReleaseBaked()
        {
            foreach (var kv in _baked)
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            _baked.Clear();
        }

        // Diagnostic (3.8.1): why each hand part is or is not hidden this frame.
        private static void LogHandDiag(Camera c, Vector2 sc, float reach, float rPx)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.Append($"[PixelHole] HandDiag frame {_frameNo}: lens centre ({sc.x:F0},{sc.y:F0}) r={rPx:F0}px; {_handSetup}");
                foreach (var r in _hands)
                {
                    if (r == null) { sb.Append(" | null"); continue; }
                    var mesh = MeshOf(r);
                    var b = r.bounds;
                    var smr = Spt50.Il2.As<SkinnedMeshRenderer>(r);
                    sb.Append($" | '{r.name}' {r.GetIl2CppType().Name} enabled={r.enabled} active={r.gameObject.activeInHierarchy} forceOff={r.forceRenderingOff} isVisible={r.isVisible} layer={r.gameObject.layer} moved={_handsMoved.ContainsKey(r)} lodHidden={_lodHidden.Contains(r)} touches={Touches(new ScreenMap(c.projectionMatrix * c.worldToCameraMatrix, c.pixelRect, c.nearClipPlane), b, sc, reach)} mesh={(mesh != null ? mesh.name + "/" + mesh.subMeshCount : "null")}");
                    if (smr != null) sb.Append($" rootBone={(smr.rootBone != null ? smr.rootBone.name : "null")} offscreen={smr.updateWhenOffscreen}");
                    sb.Append($" bounds c=({b.center.x:F2},{b.center.y:F2},{b.center.z:F2}) s=({b.size.x:F2},{b.size.y:F2},{b.size.z:F2}) cam=({c.transform.position.x:F2},{c.transform.position.y:F2},{c.transform.position.z:F2})");
                    Vector3 bs = c.WorldToScreenPoint(b.center);
                    sb.Append($" centreOnScreen=({bs.x:F0},{bs.y:F0},{bs.z:F2})");
                    OpticCompat.SharedMaterials(r, _mats);
                    sb.Append(" mats=");
                    foreach (var m in _mats)
                        sb.Append(m == null ? "null" : $"{m.name}[{(m.shader != null ? m.shader.name : "?")} deferred={DeferredPass(m)}]").Append(';');
                }
                PiPDisablerPlugin.LogSource.LogInfo(sb.ToString());
            }
            catch (Exception ex)
            {
                PiPDisablerPlugin.LogSource.LogInfo("[PixelHole] HandDiag failed: " + ex.Message);
            }
        }

        private static readonly float[] RimCos = Rim(Math.Cos), RimSin = Rim(Math.Sin);
#if SPT5
        private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> _diskEngineVerts;
#endif

        private static float[] Rim(Func<double, double> f)
        {
            var values = new float[RimSegments];
            for (int k = 0; k < RimSegments; k++) values[k] = (float)f(k * (2.0 * Math.PI / RimSegments));
            return values;
        }

        /// <summary>
        /// World point to screen, computed here: Camera.WorldToScreenPoint and nearClipPlane were asked eight times per weapon
        /// part and frame, most of the memory the mod used while aiming (4.0.1: 7.8 MB a second, a collection every few seconds).
        /// </summary>
        private readonly struct ScreenMap
        {
            private readonly float _xx, _xy, _xz, _x1, _yx, _yy, _yz, _y1, _wx, _wy, _wz, _w1;
            private readonly float _left, _bottom, _halfWidth, _halfHeight;
            internal readonly float Near;

            internal ScreenMap(Matrix4x4 m, Rect pixels, float near)
            {
                _xx = m.m00; _xy = m.m01; _xz = m.m02; _x1 = m.m03;
                _yx = m.m10; _yy = m.m11; _yz = m.m12; _y1 = m.m13;
                _wx = m.m30; _wy = m.m31; _wz = m.m32; _w1 = m.m33;
                _left = pixels.x; _bottom = pixels.y;
                _halfWidth = pixels.width * 0.5f; _halfHeight = pixels.height * 0.5f;
                Near = near;
            }

            /// <summary>Distance in front of the camera (z of WorldToScreenPoint).</summary>
            internal float Depth(float x, float y, float z) => _wx * x + _wy * y + _wz * z + _w1;

            internal void ToScreen(float x, float y, float z, float depth, out float sx, out float sy)
            {
                sx = _left + ((_xx * x + _xy * y + _xz * z + _x1) / depth + 1f) * _halfWidth;
                sy = _bottom + ((_yx * x + _yy * y + _yz * z + _y1) / depth + 1f) * _halfHeight;
            }

            internal void ToScreen(Vector3 p, out float sx, out float sy) => ToScreen(p.x, p.y, p.z, Depth(p.x, p.y, p.z), out sx, out sy);

            internal bool ToNdc(Vector3 p, out Vector3 ndc)
            {
                float w = Depth(p.x, p.y, p.z);
                if (w <= 1e-5f) { ndc = default; return false; }
                ndc = new Vector3((_xx * p.x + _xy * p.y + _xz * p.z + _x1) / w, (_yx * p.x + _yy * p.y + _yz * p.z + _y1) / w, DiskNdcZ);
                return true;
            }
        }

        // Screen box of the world bounds touches the circle (centre sc, radius reach px)?
        private static bool Touches(in ScreenMap map, Bounds b, Vector2 sc, float reach)
        {
            Vector3 c = b.center, e = b.extents;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                float x = (i & 1) == 0 ? c.x - e.x : c.x + e.x, y = (i & 2) == 0 ? c.y - e.y : c.y + e.y, z = (i & 4) == 0 ? c.z - e.z : c.z + e.z;
                float depth = map.Depth(x, y, z);
                if (depth <= map.Near) return true; // reaches behind the camera: be safe
                map.ToScreen(x, y, z, depth, out float sx, out float sy);
                if (sx < x0) x0 = sx;
                if (sy < y0) y0 = sy;
                if (sx > x1) x1 = sx;
                if (sy > y1) y1 = sy;
            }
            float dx = Math.Max(0f, Math.Max(x0 - sc.x, sc.x - x1));
            float dy = Math.Max(0f, Math.Max(y0 - sc.y, sc.y - y1));
            return dx * dx + dy * dy < reach * reach;
        }

        private static int DeferredPass(Material m)
        {
            if (_deferredPass.TryGetValue(m, out int p)) return p;
            p = -1;
            try { p = FindDeferredPass(m); } catch { p = -1; }
            _deferredPass[m] = p;
            return p;
        }

        private static int FindDeferredPass(Material m)
        {
            var shader = m.shader;
            if (shader == null) return -1;
#if SPT5
            // No pass-tag lookup in this game build: Unity names the deferred pass after its LightMode.
            for (int i = 0; i < m.passCount; i++)
                if (string.Equals(m.GetPassName(i), "DEFERRED", StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
#else
            var tag = new ShaderTagId("LightMode");
            for (int i = 0; i < m.passCount; i++)
                if (string.Equals(shader.FindPassTagValue(i, tag).name, "Deferred", StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
#endif
        }

        private static void RestoreMoved()
        {
            foreach (var kv in _moved)
                if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value;
            _moved.Clear();
            RestoreHands();
        }

        private static bool EnsureResources()
        {
            if (_depthMat == null)
            {
                var sh = Shader.Find("Hidden/Internal-Colored");
                if (sh == null) { Fail("built-in shader Hidden/Internal-Colored not found"); return false; }
                _depthMat = new Material(sh) { name = "PiPDisabler PixelHole depth", hideFlags = HideFlags.HideAndDontSave };
                _depthMat.SetInt("_SrcBlend", (int)BlendMode.Zero); // colour (all G-buffer targets) unchanged
                _depthMat.SetInt("_DstBlend", (int)BlendMode.One);
                _depthMat.SetInt("_Cull", (int)CullMode.Off);
                _depthMat.SetInt("_ZWrite", 1);
                _depthMat.SetInt("_ZTest", (int)CompareFunction.Always);
                CreateBlackMaterial();
            }
            if (_disk == null)
            {
                _disk = new Mesh { name = "PiPDisabler PixelHole disk", hideFlags = HideFlags.HideAndDontSave };
                _disk.MarkDynamic();
                _disk.vertices = _diskVerts;
                var tris = new int[RimSegments * 3];
                for (int k = 0; k < RimSegments; k++)
                {
                    tris[k * 3] = 0;
                    tris[k * 3 + 1] = 1 + k;
                    tris[k * 3 + 2] = 1 + (k + 1) % RimSegments;
                }
                // Submesh 0: depth reset (cull off). Submesh 1: both windings, for the black surface whose
                // shader culls back faces (the on-screen winding depends on the lens plane / Y flip).
                var both = new int[RimSegments * 6];
                for (int k = 0; k < RimSegments; k++)
                {
                    both[k * 6] = 0; both[k * 6 + 1] = 1 + k; both[k * 6 + 2] = 1 + (k + 1) % RimSegments;
                    both[k * 6 + 3] = 0; both[k * 6 + 4] = 1 + (k + 1) % RimSegments; both[k * 6 + 5] = 1 + k;
                }
                _disk.subMeshCount = 2;
                _disk.SetTriangles(tris, 0);
                _disk.SetTriangles(both, 1);
                // Valid normals (a zero normal would give NaN in lighting); the surface is black anyway.
                var normals = new Vector3[RimSegments + 1];
                for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.back;
                _disk.normals = normals;
            }
            return true;
        }

        // Built-in Standard shader's deferred pass writes all G-buffer targets (with Unity's own LDR/HDR
        // light-buffer encoding). Specular setup with black specular = no reflections either; the metallic
        // Standard (dielectric 4 % specular) is the fallback. Missing shader → depth reset only.
        private static void CreateBlackMaterial()
        {
            foreach (var name in new[] { "Standard (Specular setup)", "Standard" })
            {
                var sh = Shader.Find(name);
                if (sh == null) continue;
                var m = new Material(sh) { name = "PiPDisabler PixelHole black", hideFlags = HideFlags.HideAndDontSave };
                m.SetColor("_Color", Color.black);
                m.SetColor("_SpecColor", Color.black);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Glossiness", 0f);
                m.SetColor("_EmissionColor", Color.black);
                m.DisableKeyword("_EMISSION");
                int pass = FindDeferredPass(m);
                if (pass < 0) { UnityEngine.Object.Destroy(m); continue; }
                _blackMat = m;
                _blackPass = pass;
                _blackShader = name;
                return;
            }
            PiPDisablerPlugin.LogSource.LogWarning("[PixelHole] No Standard shader with a deferred pass — the sky may show the scope's inside faintly through the lens");
        }

        private static void Fail(string why)
        {
            _failedThisSession = true;
            PiPDisablerPlugin.LogSource.LogWarning($"[PixelHole] Turned off for this game session ({why}) — mesh cut used instead");
        }
    }
}
