using EFT.CameraControl;
using UnityEngine;

namespace PiPDisabler
{
    /// <summary>
    /// The game's optic system was reorganised: OpticSight no longer carries ScopeData / CameraData (its
    /// settings now live in OpticSettings modules), OpticCameraManager sets its sight itself (no OpticRetrice)
    /// and the camera manager is an interface over two implementations. The mod's old reads go through here.
    /// </summary>
    internal static class OpticCompat
    {
        // The reticle object is still a child component of the optic prefab.
        internal static ScopeData ScopeDataOf(OpticSight os)
            => os == null ? null : os.GetComponentInChildren<ScopeData>(true);

        // Where the scope looks, zero included: the game copies this transform to the optic camera every frame.
        // That was the ScopeData object; the game's own scopes carry OpticSettings there now. Never use the
        // OpticSight's own transform as a direction: its forward points at the sky.
        internal static Transform PivotOf(OpticSight os)
        {
            if (os == null) return null;
            var settings = os.OpticSettings;
            if (settings != null) return settings.transform;
            var data = ScopeDataOf(os);
            return data == null ? null : data.transform;
        }

        // Mesh reticle of the optic. The game's own scopes keep it in the optic settings' aim module (no ScopeData
        // component on them any more, so reading only that left every mesh reticle undrawn); scopes from other
        // mods may still carry the old component.
        internal static MeshReticle MeshReticleOf(OpticSight os)
        {
            if (os == null) return null;
            var aim = os.OpticSettings == null ? null : os.OpticSettings.Aim;
            if (aim != null && aim.Mesh != null)
                return new MeshReticle { Mesh = aim.Mesh, Position = aim.Position, Rotation = aim.Rotation, Scale = aim.Scale };
            var data = ScopeDataOf(os);
            var old = data == null ? null : data.Reticle;
            if (old == null || old.Mesh == null || old.Material == null) return null;
            return new MeshReticle { Mesh = old.Mesh, Material = old.Material, Position = old.Position, Rotation = old.Rotation, Scale = old.Scale };
        }

        internal sealed class MeshReticle
        {
            internal Mesh Mesh;
            internal Material Material; // null: the mesh's own vertex colours only
            internal Vector3 Position, Rotation;
            internal float Scale;
        }

        // Night vision / thermal switched on for this optic (the module exists on every scope, switched off).
        internal static bool HasNightVision(OpticSight os)
        {
            var module = os == null || os.OpticSettings == null ? null : os.OpticSettings.NightVision;
            return module != null && module.IsEnabled;
        }

        internal static bool HasThermal(OpticSight os)
        {
            var module = os == null || os.OpticSettings == null ? null : os.OpticSettings.ThermalVision;
            return module != null && module.IsEnabled;
        }

        // The camera settings of the optic (null for optics without their own camera).
        internal static IScopeCameraData CameraDataOf(OpticSight os)
        {
            if (os == null) return null;
            var settings = os.OpticSettings;
            return settings == null ? null : settings.Camera;
        }

        internal static OpticCameraManager Manager(IOpticCameraManager manager)
            => Spt50.Il2.As<OpticCameraManager>(manager);

        // Sets the manager's current sight without running the game's own enable/disable logic.
        internal static void SetCurrent(IOpticCameraManager manager, OpticSight os)
        {
            var real = Manager(manager);
            if (real != null) real._CurrentOpticSight_k__BackingField = os;
        }

        internal static void SetOpticSight(IOpticCameraManager manager, OpticSight os)
        {
            if (os == null) { SetCurrent(manager, null); return; }
            var rs = Spt50.Il2.As<OpticCameraManagerRs>(manager);
            if (rs != null) { rs.SetOpticSight(os, rs._isScreenMode); return; }
            Manager(manager)?.SetOpticSight(os);
        }

        // Hands the optic to the manager's camera updater. The render-stack manager has its own updater class and
        // answers null for the interface's Updater.
        internal static bool CopyFromOptic(IOpticCameraManager manager, OpticSight os)
        {
            var rs = Spt50.Il2.As<OpticCameraManagerRs>(manager);
            if (rs != null)
            {
                if (rs._opticUpdater == null) return false;
                rs._opticUpdater.CopyComponentFromOptic(os);
                return true;
            }
            var updater = manager == null ? null : manager.Updater;
            if (updater == null) return false;
            updater.CopyComponentFromOptic(os);
            return true;
        }

        // The camera manager's "optic enabled" step (renderer and LOD collection for the current sight).
        internal static void OnOpticEnabled()
        {
            if (!CameraManager.Exist) return;
            var instance = CameraManager.Instance;
            var rs = Spt50.Il2.As<CameraManagerRs>(instance);
            if (rs != null) { rs.OpticCameraManagerOnOpticEnabled(); return; }
            Spt50.Il2.As<CameraManagerMono>(instance)?.OpticCameraManagerOnOpticEnabled();
        }

        // Camera.onPreCull / onPostRender are game delegates here: `+=` with a method group does not compile and a
        // second converted delegate would not remove the first. One game delegate each runs the mod's own list.
        internal static class CamHooks
        {
            private static readonly System.Collections.Generic.List<System.Action<Camera>> pre = new(), post = new();
            private static System.Action<Camera>[] preRun = System.Array.Empty<System.Action<Camera>>(), postRun = System.Array.Empty<System.Action<Camera>>();
            private static Camera.CameraCallback preNative, postNative;

            internal static void AddPreCull(System.Action<Camera> hook)
            {
                if (!pre.Contains(hook)) { pre.Add(hook); preRun = pre.ToArray(); }
                if (preNative != null) return;
                preNative = (Camera.CameraCallback)(System.Action<Camera>)RunPre;
                Camera.onPreCull = Il2CppSystem.Delegate.Combine(Camera.onPreCull, preNative)?.Cast<Camera.CameraCallback>();
            }

            internal static void RemovePreCull(System.Action<Camera> hook) { if (pre.Remove(hook)) preRun = pre.ToArray(); }

            internal static void AddPostRender(System.Action<Camera> hook)
            {
                if (!post.Contains(hook)) { post.Add(hook); postRun = post.ToArray(); }
                if (postNative != null) return;
                postNative = (Camera.CameraCallback)(System.Action<Camera>)RunPost;
                Camera.onPostRender = Il2CppSystem.Delegate.Combine(Camera.onPostRender, postNative)?.Cast<Camera.CameraCallback>();
            }

            internal static void RemovePostRender(System.Action<Camera> hook) { if (post.Remove(hook)) postRun = post.ToArray(); }

            private static void RunPre(Camera camera) => Run(preRun, camera);
            private static void RunPost(Camera camera) => Run(postRun, camera);

            private static void Run(System.Action<Camera>[] hooks, Camera camera)
            {
                for (var i = 0; i < hooks.Length; i++)
                {
                    try { hooks[i](camera); }
                    catch (System.Exception ex) { PiPDisablerPlugin.DebugLogError("[CamHooks] " + ex.Message); }
                }
            }
        }

        // Unity calls that took or filled C# collections take game arrays here.
        internal static System.Collections.Generic.List<Shader> Shaders(AssetBundle bundle)
        {
            var list = new System.Collections.Generic.List<Shader>();
            if (bundle == null) return list;
            foreach (var asset in bundle.LoadAllAssets(Il2CppInterop.Runtime.Il2CppType.Of<Shader>()))
            {
                var shader = asset == null ? null : asset.TryCast<Shader>();
                if (shader != null) list.Add(shader);
            }
            return list;
        }

        internal static void SharedMaterials(Renderer renderer, System.Collections.Generic.List<Material> into)
        {
            into.Clear();
            var materials = renderer.sharedMaterials;
            if (materials == null) return;
            for (var i = 0; i < materials.Length; i++) into.Add(materials[i]);
        }

        internal static void Vertices(Mesh mesh, System.Collections.Generic.List<Vector3> into)
        {
            into.Clear();
            var vertices = mesh.vertices;
            if (vertices == null) return;
            for (var i = 0; i < vertices.Length; i++) into.Add(vertices[i]);
        }

        internal static CameraLodBiasController LodBias()
        {
            if (!CameraManager.Exist) return null;
            var instance = CameraManager.Instance;
            var rs = Spt50.Il2.As<CameraManagerRs>(instance);
            if (rs != null) return rs._cameraLodBiasController;
            return Spt50.Il2.As<CameraManagerMono>(instance)?._cameraLodBiasController;
        }
    }
}
