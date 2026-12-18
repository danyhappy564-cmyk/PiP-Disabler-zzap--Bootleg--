using BepInEx.Bootstrap;
using HarmonyLib;
using System.Reflection;

namespace PiPDisabler.Patches
{
    internal static class FOVFixCompat
    {
        private const string FOVFixPluginGuid = "com.fontaine.fovfix";
        private sealed class SkipVoidPatch(MethodBase target) : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => target;

            [PatchPrefix]
            private static bool Prefix() => SkipVoidWhenPiPActive();
        }

        private sealed class SkipBoolPatch(MethodBase target) : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => target;

            [PatchPrefix]
            private static bool Prefix(ref bool __result) => SkipBoolPatchWhenPiPActive(ref __result);
        }

        public static void Enable()
        {
            if (!BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey(FOVFixPluginGuid))
            {
                PiPDisablerPlugin.DebugLogInfo("[FOVFixCompat] FOVFix not installed, no patching O.o");
                return;
            }

            // SPT 5.0: patches go through ModulePatch (mods that call Harmony directly get disabled, SPT0014)
            void Patch(string target, string prefix)
            {
                var m = AccessTools.Method(target);
                if (prefix == nameof(SkipVoidWhenPiPActive)) new SkipVoidPatch(m).Enable();
                else new SkipBoolPatch(m).Enable();
            }

            Patch("FOVFix.FovController:ChangeMainCamFOV", nameof(SkipVoidWhenPiPActive));
            Patch("FOVFix.PwaWeaponParamsPatch:PatchPostfix", nameof(SkipVoidWhenPiPActive));
            Patch("FOVFix.SetPlayerAimingPatch:PatchPostfix", nameof(SkipVoidWhenPiPActive));
            Patch("FOVFix.FreeLookPatch:Prefix", nameof(SkipBoolPatchWhenPiPActive));
            Patch("FOVFix.LerpCameraPatch:Prefix", nameof(SkipBoolPatchWhenPiPActive));
            Patch("FOVFix.CalculateScaleValueByFovPatch:Prefix", nameof(SkipBoolPatchWhenPiPActive));

        }

        private static bool SkipVoidWhenPiPActive()
            => !Settings.ModEnabled.Value || !ScopeLifecycle.IsScoped || ScopeLifecycle.IsModBypassedForCurrentScope;

        private static bool SkipBoolPatchWhenPiPActive(ref bool __result)
        {
            if (!Settings.ModEnabled.Value || !ScopeLifecycle.IsScoped || ScopeLifecycle.IsModBypassedForCurrentScope)
                return true;

            __result = true;
            return false;
        }
    }
}