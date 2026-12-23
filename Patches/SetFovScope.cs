using System.Reflection;
using EFT.CameraControl;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace PiPDisabler.Patches
{
    /// <summary>
    /// The camera manager's SetFov(fov, duration, force), for both camera managers the game has. While
    /// ProceduralWeaponAnimation.OnAimOrPoseChanged or Player.Look runs (they mark their span), the FOV they
    /// set goes through the same decisions the mod used to splice into those two methods.
    /// ModulePatch only looks at the patch class itself, so each class carries its own prefix.
    /// </summary>
    internal static class SetFovScope
    {
        private static bool _own;

        /// <summary>
        /// The mod's own FOV change. Aiming starts inside OnAimOrPoseChanged, so without the mark the prefix below took
        /// the mod's zoom for the game's call and dropped it: high-power scopes stayed at 35 degrees.
        /// </summary>
        internal static void Apply(float fov, float duration, bool force)
        {
            bool outer = _own;
            _own = true;
            try { CameraManager.Instance.SetFov(fov, duration, force); }
            finally { _own = outer; }
        }

        internal static bool Decide(ref float targetFov, float duration, ref bool force)
        {
            if (_own) return true;
            try
            {
                if (PWAMethod23Patch.InScope)
                    return PWAMethod23Patch.SetFovWithOverride(ref targetFov, duration, ref force);
                if (FreelookTracker.LookDepth > 0)
                    FreelookTracker.LookSetFovInterceptor(ref targetFov);
            }
            catch (System.Exception ex) { PiPDisablerPlugin.DebugLogError("[SetFovScope] " + ex.Message); }
            return true;
        }
    }

    internal sealed class SetFovScopeRsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(CameraManagerRs), nameof(CameraManagerRs.SetFov), new[] { typeof(float), typeof(float), typeof(bool) });

        [PatchPrefix]
        private static bool Prefix(ref float __0, float __1, ref bool __2) => SetFovScope.Decide(ref __0, __1, ref __2);
    }

    internal sealed class SetFovScopeMonoPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(CameraManagerMono), nameof(CameraManagerMono.SetFov), new[] { typeof(float), typeof(float), typeof(bool) });

        [PatchPrefix]
        private static bool Prefix(ref float __0, float __1, ref bool __2) => SetFovScope.Decide(ref __0, __1, ref __2);
    }
}
