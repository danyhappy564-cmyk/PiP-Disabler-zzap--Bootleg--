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

            // SPT 5.0: patches go through ModulePatch (mods that call Harmony directly get disabled, SPT0014).
            // FOV Fix builds differ in hook names and return types. A hook that is missing is skipped: it must never stop this mod from loading.
            void Patch(string type, params string[] names)
            {
                var t = AccessTools.TypeByName("FOVFix." + type);
                MethodInfo m = null;
                foreach (var name in names)
                {
                    m = t?.GetMethod(name, AccessTools.allDeclared);
                    if (m != null) break;
                }

                if (m == null)
                {
                    PiPDisablerPlugin.LogSource?.LogWarning($"[FOVFixCompat] FOVFix.{type} has no {string.Join("/", names)}, skipped");
                    return;
                }

                try
                {
                    if (m.ReturnType == typeof(bool)) new SkipBoolPatch(m).Enable();
                    else new SkipVoidPatch(m).Enable();
                }
                catch (System.Exception e)
                {
                    PiPDisablerPlugin.LogSource?.LogWarning($"[FOVFixCompat] FOVFix.{type}.{m.Name} not patched: {e.Message}");
                }
            }

            Patch("FovController", "ChangeMainCamFOV");
            Patch("PwaWeaponParamsPatch", "PatchPostfix", "Postfix");
            Patch("SetPlayerAimingPatch", "PatchPostfix", "Postfix");
            Patch("FreeLookPatch", "Prefix", "PatchPrefix");
            Patch("LerpCameraPatch", "Prefix", "PatchPrefix");
            Patch("CalculateScaleValueByFovPatch", "Prefix", "PatchPrefix");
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