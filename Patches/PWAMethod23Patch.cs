using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EFT.Animations;
using EFT.CameraControl;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace PiPDisabler.Patches
{
    /// <summary>
    /// Rewrites ProceduralWeaponAnimation.OnAimOrPoseChanged's SetFov call so
    /// EFT's pose updates do not reset the scoped FOV.
    /// </summary>
    internal sealed class PWAMethod23Patch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(ProceduralWeaponAnimation), nameof(ProceduralWeaponAnimation.OnAimOrPoseChanged),
                new[] { typeof(bool) });

        [PatchPrefix]
        private static void Prefix(ProceduralWeaponAnimation __instance)
        {
            if (__instance == null) return;
            FovOverrideContext.CurrentPwa = __instance;
        }

        // The game's methods carry no IL to rewrite here: OnAimOrPoseChanged marks its span instead, and the
        // camera manager's SetFov prefix (SetFovScope) asks SetFovWithOverride while it is set.
        [PatchFinalizer]
        private static void Finalizer()
        {
            FovOverrideContext.CurrentPwa = null;
        }

        internal static bool InScope => FovOverrideContext.CurrentPwa != null;

        // true: let the game's SetFov run with targetFov/force (possibly changed); false: skip it.
        internal static bool SetFovWithOverride(ref float targetFov, float duration, ref bool force)
        {
            var pwa = FovOverrideContext.CurrentPwa;

            bool modZoomEnabled =
                Settings.ModEnabled.Value;

            bool isAdsOptic = false;
            if (pwa != null && pwa.IsAiming && !pwa.Sprint)
            {
                try { isAdsOptic = pwa.CurrentScope.IsOptic; }
                catch { isAdsOptic = false; }
            }

            if (pwa != null &&
                modZoomEnabled &&
                ScopeLifecycle.IsScoped &&
                !ScopeLifecycle.IsModBypassedForCurrentScope &&
                !FreelookTracker.IsFreelooking &&
                isAdsOptic)
            {
                float zoomBaseFov = FovController.MagnificationBaselineFov;
                float zoomedFov = FovController.ComputeZoomedFov();
                bool smoothScopeFov = FovController.IsSmoothScopeFovActive();

                if (zoomedFov >= 0.5f && (smoothScopeFov || zoomedFov <= zoomBaseFov))
                {
                    if (FovController.HasFovChanged(zoomedFov))
                    {
                        FovController.TrackAppliedFov(zoomedFov);
                        FreelookTracker.CacheAppliedFov(zoomedFov);
                        targetFov = zoomedFov; force = false;
                        return true;
                    }
                    return false;
                }
            }

            // Block EFT's method_23 FOV writes while ADS with an optic.
            // Pose changes (stand/crouch/prone) call method_23 and can stomp zoom.
            if (modZoomEnabled &&
                ScopeLifecycle.IsScoped &&
                !ScopeLifecycle.IsModBypassedForCurrentScope &&
                isAdsOptic)
                return false;

            // After scope exit, RestoreFov protects the ADS transition FOV. Once ADS
            // ends, EFT's normal base-FOV write must be allowed through immediately.
            if (ScopeLifecycle.HasPostExitRestore)
            {
                if (pwa != null && !pwa.IsAiming)
                {
                    ScopeLifecycle.ClearPostExitRestore();
                }
                else
                {
                    float restoreFov = ScopeLifecycle.PostExitRestoreFov;
                    if (Mathf.Abs(targetFov - restoreFov) > FovController.FovChangeThreshold)
                        return false;
                }
            }

            return true;
        }

        private static class FovOverrideContext
        {
            [System.ThreadStatic]
            internal static ProceduralWeaponAnimation CurrentPwa;
        }
    }
}
