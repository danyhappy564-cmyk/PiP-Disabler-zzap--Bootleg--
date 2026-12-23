using System;
using SPTushonka.Reflection.Patching;

namespace PiPDisabler.Patches
{
    internal static class Patcher
    {
        private static bool _enabled;

        public static void Enable()
        {
            if (_enabled) return;
            _enabled = true;
            SafeEnable<OpticSightOnEnablePatch>();
            SafeEnable<OpticSightOnDisablePatch>();
            SafeEnable<TacticalRangeFinderOnEnablePatch>();
            SafeEnable<TacticalRangeFinderIgnoreLocalBodyPatch>();
            SafeEnable<ChangeAimingModePatch>();
            SafeEnable<ChangeAimingModeIndexPatch>();
            SafeEnable<SetScopeModePatch>();
            SafeEnable<PlayerOnSetInHandsPatch>();
            SafeEnable<PlayerSetInventoryOpenedPatch>();
            SafeEnable<OpticCameraManagerEnableOptic_NoPipPatch>();
            SafeEnable<OpticCameraManagerSetResolution_NoPipPatch>();
            SafeEnable<CameraClassOnOpticEnabled_NoPipPatch>();
            SafeEnable<MainCameraLodBiasSetByFovPatch>();
            SafeEnable<PiPDisabler.OpticComponentUpdaterCopyComponentFromOptic_DisablePiP>();
            SafeEnable<ScopeZoomReadinessPatch>();
            SafeEnable<ZoomSensitivityPatch>();
            SafeEnable<PiPDisabler.OpticComponentUpdaterLateUpdate_DisablePiP>();
            SafeEnable<PiPDisabler.OpticCameraUpdaterRsLateUpdate_DisablePiP>();
            SafeEnable<PiPDisabler.OpticSightLensFade_NoPipPatch>();
            SafeEnable<PWAMethod23Patch>();
            SafeEnable<PlayerLookPatch>();
            SafeEnable<SetFovScopeRsPatch>();
            SafeEnable<SetFovScopeMonoPatch>();
            SafeEnable<WeaponScalingPatch>();
            SafeEnable<HoldWeaponScalePatch>();
            SafeEnable<MuzzleEffectsPatch>();
            SafeEnable<HoldMountedWeaponScalePatch>();
            VisualRecoilCompensationPatch.Enable();
            SafeEnable<GrassMotionVectorSuppressionPatch>();
            SafeEnable<GrassMotionVectorGetterPatch>();
            SafeEnable<PWAWeaponRootZOffsetPatch>();
            SafeEnable<FireModeSwitchMovementPatch>();
            SafeEnable<MagnificationSwitchMovementContextPatch>();
            SafeEnable<ModToggleTriggerMovementPatch>();
#if SPT5
            // BetterSpring.ApplyVelocity(Vector3) is folded into its callers here and the velocity it adds cannot be told
            // apart from the spring's own afterwards, so only the per-component overload is scaled on this build.
            SafeEnable<SwayComponentVelocityFovScalingPatch>();
            SafeEnable<SpringVectorAccelerationFovScalingPatch>(); // covers both AddAcceleration overloads here
#else
            SafeEnable<SwayVectorVelocityFovScalingPatch>();
            SafeEnable<SwayComponentVelocityFovScalingPatch>();
            SafeEnable<SpringVectorAccelerationFovScalingPatch>();
            SafeEnable<SpringComponentAccelerationFovScalingPatch>();
#endif
            SafeEnable<RecoilReturnToZeroPatch>();
            SafeEnable<AimWalkSwayWalkPatch>();
            SafeEnable<AimWalkSwayMotionPatch>();
#if !SPT5
            // The FarAimPlane getter is folded into its callers on this game build; the walk-sway part still applies.
            SafeEnable<AimHeadBobCameraPatch>();
#endif
            FikaCompat.Enable();
            FOVFixCompat.Enable();
            try { DERPCompat.Enable(); }
            catch (Exception ex) { PiPDisablerPlugin.LogSource?.LogWarning("[DERPCompat] skipped: " + ex.Message); }

        }

        private static void SafeEnable<T>() where T : ModulePatch, new()
        {
            try
            {
                new T().Enable();
            }
            catch (Exception ex)
            {
                // Always logged (not gated by Debug Logging): a patch that fails to apply
                // silently disables part of the mod and is otherwise invisible in LogOutput.log.
                PiPDisablerPlugin.LogSource.LogError($"[Patcher] Failed to enable {typeof(T).Name}: {ex.Message}");
            }
        }
    }
}
