using System.Reflection;
using EFT.Animations;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace PiPDisabler.Patches
{
    internal sealed class RecoilReturnToZeroPatch : ModulePatch
    {
#if SPT5
        // CalculateAfterRecoilWeaponOffset is folded into CalculateRecoil (the per-shot recoil step) in this
        // game build, so a patch on it never runs. Reset the offset after the whole step instead.
        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(NewRotationRecoilProcess), nameof(NewRotationRecoilProcess.CalculateRecoil));

        [PatchPostfix]
        private static void Postfix(NewRotationRecoilProcess __instance)
        {
            if (__instance == null ||
                !Settings.ModEnabled.Value ||
                !Settings.ForceRecoilReturnToZero.Value)
            {
                return;
            }

            __instance._afterRecoilDefaultPosition = Vector2.zero;
        }
#else
        private static readonly PropertyInfo _afterRecoilDefaultPositionField =
            AccessTools.Property(typeof(NewRotationRecoilProcess), "_afterRecoilDefaultPosition");

        protected override MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(NewRotationRecoilProcess), nameof(NewRotationRecoilProcess.CalculateAfterRecoilWeaponOffset));

        [PatchPostfix]
        private static void Postfix(NewRotationRecoilProcess __instance)
        {
            if (__instance == null ||
                !Settings.ModEnabled.Value ||
                !Settings.ForceRecoilReturnToZero.Value)
            {
                return;
            }

            _afterRecoilDefaultPositionField?.SetValue(__instance, Vector2.zero);
        }
#endif
    }
}
