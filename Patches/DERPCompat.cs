using BepInEx.Bootstrap;
using EFT;
using HarmonyLib;
using System.Reflection;

namespace PiPDisabler.Patches
{
    internal static class DERPCompat
    {
        private const string DERPFixPluginGuid = "com.Shibatsu.DynamicExternalResolution";
        private sealed class SetResolutionAimPatch(MethodBase target) : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => target;

            [PatchPrefix]
            private static bool Prefix() => SetResolutionAimPrefix();
        }
        public static void Enable()
        {
            if (!BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey(DERPFixPluginGuid))
            {
                PiPDisablerPlugin.DebugLogInfo("[DERPCompat] DynamicExternalResolution not installed, no patching O.o");
                return;
            }

            var patchesType = AccessTools.TypeByName("DynamicExternalResolution.DynamicExternalResolutionPatches");

            var setResolutionAim = AccessTools.Method(patchesType, "SetResolutionAim");


            // SPT 5.0: patches go through ModulePatch (mods that call Harmony directly get disabled, SPT0014)
            new SetResolutionAimPatch(setResolutionAim).Enable();

            PiPDisablerPlugin.DebugLogInfo("[DERPCompat] Patched DynamicExternalResolution SetResolutionAim.");

        }

        private static bool SetResolutionAimPrefix()
        {
            if (!Settings.ModEnabled.Value)
                return true;

            if (ScopeLifecycle.IsCurrentOrPendingOpticBypassed() || ScopeLifecycle.IsLastOpticNameBypassed())
            {
                PiPDisablerPlugin.DebugLogInfo("[DERPCompat] Allowing DERP.");
                return true;
            }

            PiPDisablerPlugin.DebugLogInfo("[DERPCompat] No DERP today");
            return false;
        }
    }
}
