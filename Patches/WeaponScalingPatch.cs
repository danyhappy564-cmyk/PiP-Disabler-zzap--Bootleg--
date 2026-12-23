using Bsg.GameSettings;
using Comfort.Common;
using System.Reflection;
using EFT;
using EFT.CameraControl;
using EFT.Settings;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace PiPDisabler.Patches
{
    internal sealed class WeaponScalingPatch : ModulePatch
    {
        private static bool _isActive;
        private static bool _suppressCompensationOverride;
        private static float _lastLoggedScale = -1f;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(Player), nameof(Player.SetCompensationScale));
        }
        // Upstream 2.0 (2026-10-04): follow every FOV step (the SetFov coroutine runs after
        // Update), so the weapon scale no longer lags the zoom animation by a frame.
        private static ICameraManager _fovEventSource;

        public static void CaptureBaseState()
        {
            UnsubscribeFovChanged();
            var os = ScopeLifecycle.ActiveOptic;
            if (os == null) { _isActive = false; return; }
            _isActive = true;
            SubscribeFovChanged();
        }

        private static void SubscribeFovChanged()
        {
            try
            {
                if (!CameraManager.Exist || CameraManager.Instance == null) return;
                _fovEventSource = CameraManager.Instance;
                _fovHandler ??= (Il2CppSystem.Action<float>)(System.Action<float>)OnFovChanged; _fovEventSource.add_OnFovChanged(_fovHandler); // the same game delegate must be removed later
            }
            catch { _fovEventSource = null; }
        }

        private static void UnsubscribeFovChanged()
        {
            if (_fovEventSource == null) return;
            try { if (_fovHandler != null) _fovEventSource.remove_OnFovChanged(_fovHandler); }
            catch { }
            _fovEventSource = null;
        }

        private static Il2CppSystem.Action<float> _fovHandler;
        private static void OnFovChanged(float currentFov)
        {
            if (_isActive) UpdateScale();
        }

        public static void UpdateScale()
        {
            if (!_isActive) return;
            var player = GetMainPlayer();
            if (player == null) return;
            if (!TryGetScale(out float scale)) return;

            player.RibcageScaleCurrentTarget = scale;
            player.RibcageScaleCurrent = scale;
            LogScale(scale);
        }

        /// <summary>
        /// Upstream 2.0 FOV Fix Behaviour handling: at the game's own FOV (the 1x view) the vanilla
        /// scale is left alone; between 35° and that FOV the weapon blends from 1.0 down to 0.65.
        /// </summary>
        private static bool TryGetScale(out float scale)
        {
            // 3.6: same scope looks the same on every weapon (eyepiece distance normalised).
            scale = EyeDistanceNormalizer.Apply(GetManualScale());
            if (!Settings.FOVFixBehaviour.Value || !CameraManager.Exist || CameraManager.Instance == null)
                return true;

            float fov = CameraManager.Instance.Fov;
            if (Mathf.Abs(fov - GetVanillaSettingsFov()) < 0.01f)
                return false;

            if (fov > 35f)
                scale = Mathf.Lerp(1f, 0.65f, Mathf.InverseLerp(35f, 75f, fov));
            return true;
        }

        /// <summary>
        /// Right before the game applies the scale to the weapon. The game first pulls it towards its own target by an amount
        /// that depends on the frame time; set any earlier, the weapon ended up a little nearer or farther every frame and the
        /// whole scope pulsed on screen (10 px every frame, up to 100 px on a slow one).
        /// </summary>
        internal static void HoldScale(Player player)
        {
            if (!_isActive || player == null || !player.IsYourPlayer || !ScopeLifecycle.IsScoped || ScopeLifecycle.IsModBypassedForCurrentScope) return;
            if (!TryGetScale(out float scale)) return;
            player.RibcageScaleCurrentTarget = scale;
            player.RibcageScaleCurrent = scale;
        }

        public static void RestoreScale()
        {
            UnsubscribeFovChanged();
            _isActive = false;
            RestoreVanillaScale();
        }

        public static void RestoreScaleForFreelook()
        {
            if (!_isActive) return;
            RestoreVanillaScale();
        }

        private static void RestoreVanillaScale()
        {
            var player = GetMainPlayer();
            if (player == null) return;
            int settingsFov = GetVanillaSettingsFov();
            _suppressCompensationOverride = true;
            try
            {
                player.OnFovUpdatedEvent(settingsFov);
                player.RibcageScaleCurrent = player.RibcageScaleCurrentTarget;
            }
            finally
            {
                _suppressCompensationOverride = false;
            }
        }

    /// <summary>
    /// The set weapon scale, corrected for what the player sees: the lens keeps its size on screen when extra zoom (zoom
    /// multiplier, Baseline FOV) narrows the view, and never gets bigger than "Largest Scope Size". The lens circle's radius
    /// on screen is lens / (distance x tan(fov/2)) and the eyepiece's distance is scale x reference distance, so both
    /// corrections are plain factors on the scale. Without them 20x-35x scopes and any extra zoom filled the whole screen.
    /// </summary>
    private static float GetManualScale()
    {
        float scale = GetSetScale();
        if (!CameraManager.Exist || CameraManager.Instance == null) return scale;

        float half = Mathf.Tan(Mathf.Clamp(CameraManager.Instance.Fov, 0.1f, 120f) * Mathf.Deg2Rad * 0.5f);
        float extra = FovController.ExtraZoom();
        if (TryGetSteadyScale(half, extra, scale, out float steady)) return steady;
        if (extra > 1f)
            scale *= Mathf.Clamp(Mathf.Tan(FovController.MagnificationBaselineFov * Mathf.Deg2Rad * 0.5f) / half, 1f, extra); // grows with the zoom animation
        else if (extra < 1f)
            scale = Mathf.Max(scale * extra, Mathf.Min(scale, 0.6f)); // not closer than ~10 cm

        float share = GetLensShare();
        float lens = GetLensRadius();
        if (lens <= 0f) return scale;
        float reference = Mathf.Clamp(Settings.ReferenceEyeDistanceMm.Value, 50f, 600f) / 1000f;
        return Mathf.Max(scale, lens / (share * reference * half));
    }

    /// <summary>
    /// Scopes with more than one magnification: the lens is "Largest Scope Size" at every magnification, like a real scope,
    /// whose tube does not change when you turn the ring. Before, it grew from low to high power until the limit stopped it.
    /// </summary>
    private static bool TryGetSteadyScale(float half, float extra, float setScale, out float scale)
    {
        scale = 0f;
        float share = GetLensShare();
        float lens = GetLensRadius();
        var range = FovController.GetTemplateZoomRange();
        float low = Mathf.Max(1f, Mathf.Min(range.min, range.max)), high = Mathf.Max(range.min, range.max);
        if (lens <= 0f || high <= low * 1.01f) return false;

        float reference = Mathf.Clamp(Settings.ReferenceEyeDistanceMm.Value, 50f, 600f) / 1000f;
        // the widest view this scope has; while the camera is wider than that (aiming in and out) the weapon does not come closer
        float widest = Mathf.Tan(FovController.MagnificationBaselineFov * Mathf.Deg2Rad * 0.5f) / (low * FovController.ExtraZoomAt(low));
        float nearest = Mathf.Min(setScale, 0.6f); // not closer than ~10 cm
        // At 1x that distance can make the lens smaller than asked for. Every other magnification takes that size too,
        // otherwise the scope grows as soon as the ring is turned.
        share = Mathf.Min(share, lens / (nearest * reference * widest));
        scale = lens / (share * reference * Mathf.Min(half, widest));
        return true;
    }

    /// <summary>
    /// How much of the screen height the lens may fill: "Largest Scope Size" with the player's own size multiplier on top.
    /// The multiplier used to come after the limit, so its lowest value made the lens 1.4 times as tall as the screen.
    /// </summary>
    private static float GetLensShare() =>
        Mathf.Clamp(Settings.LargestScopeSize.Value / Mathf.Max(PerScopeMeshSurgerySettings.GetOwnWeaponScale(), 0.01f), 0.3f, 0.9f);

    private static OpticSight _lensOptic;
    private static float _lensRadius, _lensCheckAt;

    private static float GetLensRadius()
    {
        var os = ScopeLifecycle.ActiveOptic;
        if (os == null) return 0f;
        if (os == _lensOptic && (_lensRadius > 0f || Time.unscaledTime < _lensCheckAt)) return _lensRadius;
        _lensOptic = os;
        _lensCheckAt = Time.unscaledTime + 0.2f; // no lens mesh found: look again, not every frame
        var root = ScopeHierarchy.FindScopeRoot(os.transform);
        float r = root != null ? LensTransparency.GetEyepieceLensRadius(root) : 0f;
        _lensRadius = r > 0.003f && r < 0.05f ? r : 0f;
        return _lensRadius;
    }

    private static float GetSetScale()
    {
        if (!PerScopeMeshSurgerySettings.TryGetWeaponScale(out float minScale, out float maxScale))
            return Settings.ManualWeaponScale.Value * Settings.GlobalScopeScalingMultiplier.Value;

        // This scope has its own weapon scale: the global multiplier does not stack on top.

        if (TryGetSingleModeScale(minScale, out float singleModeScale))
            return singleModeScale;

            float t = GetCurrentMagnificationT();
            return Mathf.Lerp(minScale, maxScale, t);
        }

        private static bool TryGetSingleModeScale(float targetScale, out float scale)
        {
            scale = 0f;

            var range = FovController.GetTemplateZoomRange();
            float minZoom = Mathf.Min(range.min, range.max);
            float maxZoom = Mathf.Max(range.min, range.max);
            if (minZoom <= 0.1f || maxZoom <= 0.1f || !Mathf.Approximately(minZoom, maxZoom))
                return false;

            if (maxZoom <= 1.01f)
            {
                scale = targetScale;
                return true;
            }

            float t = FovController.GetVisualZoomPosition();
            scale = Mathf.Lerp(1f, targetScale, t);
            return true;
        }

        private static float GetCurrentMagnificationT()
        {
            var range = FovController.GetTemplateZoomRange();
            float minZoom = Mathf.Min(range.min, range.max);
            float maxZoom = Mathf.Max(range.min, range.max);
            if (minZoom <= 0.1f || maxZoom <= 0.1f)
                return FovController.GetVisualZoomPosition();

            if (Mathf.Approximately(minZoom, maxZoom))
                return FovController.GetVisualZoomPosition();

            float currentMagnification = GetCurrentFovMagnification();
            return Mathf.Clamp01(Mathf.InverseLerp(minZoom, maxZoom, currentMagnification));
        }

        private static float GetCurrentFovMagnification()
        {
            if (!CameraManager.Exist)
                return FovController.GetVisualMagnification();

            float currentFov = Mathf.Max(0.1f, CameraManager.Instance.Fov);
            float baseFovRad = FovController.MagnificationBaselineFov * Mathf.Deg2Rad;
            float currentFovRad = currentFov * Mathf.Deg2Rad;
            // In the scope's own magnification: with a zoom multiplier of 2 a 3-20x scope at 3x was taken for 6x here.
            return Mathf.Max(1f, Mathf.Tan(baseFovRad * 0.5f) / Mathf.Tan(currentFovRad * 0.5f) / FovController.ExtraZoom());
        }

        private static void LogScale(float scale)
        {
            if (!Settings.DebugLogging.Value) return;
            if (System.Math.Abs(scale - _lastLoggedScale) < 0.01f) return;

            _lastLoggedScale = scale;
            PiPDisablerPlugin.DebugLogInfo($"[WeaponScaling] manual scale={scale:F3}");
        }

        internal static int GetVanillaSettingsFov()
        {
            // Must be the game's settings FOV, not CameraManager.Fov: this runs on scope exit while
            // the camera is still zoomed, and feeding the zoomed FOV left the weapon mis-scaled.
            try
            {
                if (Singleton<SettingsManager>.Instantiated)
                    return Singleton<SettingsManager>.Instance.Game.Settings.FieldOfView;
            }
            catch { }
            return 75;
        }

        [PatchPostfix]
        private static void Postfix(Player __instance)
        {
            if (!__instance.IsYourPlayer) return;
            if (_suppressCompensationOverride) return;
            if (!ScopeLifecycle.IsScoped) return;
            if (ScopeLifecycle.IsModBypassedForCurrentScope) return;
            if (!_isActive) return;
            if (!TryGetScale(out float scale)) return;

            __instance.RibcageScaleCurrentTarget = scale;
            __instance.RibcageScaleCurrent = scale;
            LogScale(scale);
        }

        private static Player GetMainPlayer()
            => Helpers.GetLocalPlayer();
    }

    internal sealed class HoldWeaponScalePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(FirstPersonStrategy), nameof(FirstPersonStrategy.ApplyFovAdjustments), new[] { typeof(EFT.Animations.ProceduralWeaponAnimation), typeof(Player) });

        [PatchPrefix]
        private static void Prefix(Player __1) => WeaponScalingPatch.HoldScale(__1);
    }

    // the same on a bipod or with the weapon rested
    internal sealed class HoldMountedWeaponScalePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(MountingStrategy), nameof(MountingStrategy.ApplyFovAdjustments), new[] { typeof(EFT.Animations.ProceduralWeaponAnimation), typeof(Player) });

        [PatchPrefix]
        private static void Prefix(Player __1) => WeaponScalingPatch.HoldScale(__1);
    }
}
