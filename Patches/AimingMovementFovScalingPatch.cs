using System.Reflection;
using EFT.Animations;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace PiPDisabler.Patches
{
    internal sealed class SpringVectorAccelerationFovScalingPatch : ModulePatch
    {
#if SPT5
        // Both AddAcceleration overloads add into ForceAccumulator, which FixedUpdate spends; the Vector3 one is
        // folded into its callers in this game build. Scaling the pending force once before it is spent covers both
        // (SpringComponentAccelerationFovScalingPatch is left off so nothing is scaled twice).
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(Spring), nameof(Spring.FixedUpdate));

        [PatchPrefix]
        private static void Prefix(Spring __instance)
        {
            if (__instance == null || !SwayFovScaling.TryGetScale(out float scale)) return;
            Vector3 pending = __instance.ForceAccumulator;
            if (pending != Vector3.zero) __instance.ForceAccumulator = pending * scale;
        }
#else
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(Spring), nameof(Spring.AddAcceleration),
                new[] { typeof(Vector3) });

        [PatchPrefix]
        private static void Prefix(ref Vector3 acceleration)
        {
            if (!SwayFovScaling.TryGetScale(out float scale)) return;
            acceleration *= scale;
        }
#endif
    }

    internal sealed class SpringComponentAccelerationFovScalingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(Spring), nameof(Spring.AddAcceleration),
                new[] { typeof(int), typeof(float) });

        [PatchPrefix]
        private static void Prefix(ref float val)
        {
            if (!SwayFovScaling.TryGetScale(out float scale)) return;
            val *= scale;
        }
    }
}
