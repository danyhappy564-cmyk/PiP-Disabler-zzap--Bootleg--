using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace PiPDisabler.Patches
{
    /// <summary>
    /// The game throws the muzzle flash, smoke and heat haze while the weapon is still at its unscaled place, about half a
    /// metre from the eye. With the weapon scaled for the scope the muzzle is drawn metres further away, so the smoke hung in
    /// front of the scope. While the weapon is scaled the shot's effects wait for the same frame's render, when the weapon
    /// stands where it is drawn, and the smoke is stretched the way the weapon is.
    /// </summary>
    internal sealed class MuzzleEffectsPatch : ModulePatch
    {
        private const float NormalAimFov = 35f; // the game's own view while aiming through a scope

        private static bool _running;

        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(MuzzleManager), nameof(MuzzleManager.Shot));

        [PatchPrefix]
        private static bool Prefix(MuzzleManager __instance, bool __0, float __1)
        {
            if (_running || !ScopeLifecycle.IsScoped || ScopeLifecycle.IsModBypassedForCurrentScope) return true;
            var hands = Helpers.GetLocalPlayer()?.HandsController;
            var weapon = hands == null ? null : hands.ControllerGameObject;
            if (weapon == null || !__instance.transform.IsChildOf(weapon.transform)) return true;

            MeshSurgeryManager.RunAtRender(() => Replay(__instance, __0, __1));
            return false;
        }

        private static void Replay(MuzzleManager muzzle, bool visible, float sqrDistance)
        {
            if (muzzle == null) return; // weapon put away in the same frame
            var fumes = muzzle._muzzleFumes;
            int count = fumes == null ? 0 : fumes.Length;
            var set = new (float size, float speed, float cone, float start)[count];
            for (var i = 0; i < count; i++)
                if (fumes[i] != null) set[i] = (fumes[i].Size, fumes[i].Speed, fumes[i].ConusSize, fumes[i].StartPos);

            _running = true;
            try
            {
                bool stretched = GetStretch(out Vector3 view, out float along, out float across);
                for (var i = 0; i < count; i++)
                {
                    var f = fumes[i];
                    if (f == null) continue;
                    f.UpdateValues(); // smoke speed includes how far the muzzle moved; the jump to the drawn place is not movement
                    if (!stretched) continue;

                    // Same path on screen as in the game's own view: "along" the view and "across" it stretch differently.
                    float forward = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(f.transform.up, view)));
                    float stretch = Mathf.Sqrt(forward * forward * along * along + (1f - forward * forward) * across * across);
                    f.Size *= across;
                    f.Speed *= stretch;
                    f.StartPos *= stretch;
                    f.ConusSize *= across / stretch;
                }
                muzzle.Shot(visible, sqrDistance);
            }
            finally
            {
                _running = false;
                for (var i = 0; i < count; i++)
                    if (fumes[i] != null) (fumes[i].Size, fumes[i].Speed, fumes[i].ConusSize, fumes[i].StartPos) = set[i];
            }
        }

        /// <summary>How far the weapon is stretched along the view, and what that makes of a size across it at the current zoom.</summary>
        private static bool GetStretch(out Vector3 view, out float along, out float across)
        {
            view = Vector3.forward;
            along = across = 1f;
            var player = Helpers.GetLocalPlayer();
            var camera = Helpers.GetMainCamera();
            if (player == null || camera == null || player.RibcageScaleCurrent < 0.01f) return false;
            along = player.RibcageScaleCurrent;
            view = camera.transform.forward;
            across = along * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f) / Mathf.Tan(NormalAimFov * Mathf.Deg2Rad * 0.5f);
            return true;
        }
    }
}
