<p align="center">
  <a href="README.md"><img alt="한국어" src="https://img.shields.io/badge/%ED%95%9C%EA%B5%AD%EC%96%B4-%ED%95%9C%EA%B5%AD%EC%96%B4%EB%A1%9C%20%EB%B3%B4%EA%B8%B0-6e7681?style=for-the-badge"></a>
  <a href="README.en.md"><img alt="English (this page)" src="https://img.shields.io/badge/English-This%20page-1f6feb?style=for-the-badge"></a>
</p>

# PiP-Disabler-zzap--Bootleg- (SPT 5.0 port)

**Currently for SPT 5.0**

On SPT 4.1, use the [previous release (v3.8.1)](https://github.com/danyhappy564-cmyk/PiP-Disabler-zzap--Bootleg--/releases/tag/v3.8.1). Its source is on the [`4.1` branch](https://github.com/danyhappy564-cmyk/PiP-Disabler-zzap--Bootleg--/tree/refs/heads/4.1).

---

### ⚠️ IMPORTANT NOTICE / DISCLAIMER

- **Original Author:** Fiodorwellfme (Fiodor)
- **Original Repository:** PiP-Disabler
- **Original Link:** https://github.com/Fiodorwellfme/PiP-Disabler
- **License:** MIT License — Copyright (c) 2026 Fiodorwellfme (see `LICENSE`)

1. **Reflection & Take-Downs:** I deeply reflect on the ECOT incident. As an AI-assisted "vibe coder," I will immediately delete files if the original authors ask.
2. **No Re-Distribution:** These ported builds are unverified, temporary fixes. Please do NOT re-upload or share them anywhere else.
3. **Do Not Pester Original Authors:** Never report bugs or pester original modders regarding issues from my unofficial ports.
4. **Full Credit & Respect:** I will always credit original creators on GitHub and prioritize their decisions above all else.
5. **Support Original Creators:** Instead of using my ports, please visit the original authors' Forge pages to leave kind words or tips.

---

## Changelog

The full changelog (86 entries) is in the [`changelog/`](changelog/) folder, 10 per file (higher number = newer, latest: [`CHANGELOG-009.md`](changelog/CHANGELOG-009.md)). Per-release summaries: [Releases](../../releases).

## What this mod does

When aiming through a magnified scope, the original game renders the scene **twice**: the normal view and a magnified view inside the lens (PiP). This mod disables the lens view and uses the following approach to reduce the FPS drop while aiming.

- Magnifies the main camera itself (reduces FOV)
- Cuts away parts of the scope body model that obstruct your view in real time
- Draws the reticle separately in the center of the screen

The following scopes are automatically excluded (they use the game's original rendering).

- Night vision and thermal scopes (`Auto Disable For NV/Thermals`)
- Scopes with a rangefinder
- Scopes with names listed in `Auto Bypass Name Contains` (default: `d-evo; scope_ags_npz_pag17_2,7x`)
- Blacklisted scopes, or scopes absent from the whitelist when whitelist mode is enabled

Scopes whose zoom data is not initialized wait until it is ready. This prevents repeated `ScopeZoomHandler.method_2` errors during weapon transitions while preserving native zoom calculations for initialized scopes. The validity guard remains active when PiP replacement is disabled in F12.

4.0.3: fixed a short freeze at the start of the first raid after launching the game.

4.0.2: the black ring around the scope and the reticle now move together with the zoom when you change magnification while aiming.

Changed in 4.0.1:

- **Missing reticles fixed**: SPT 5.0 keeps reticle data in a new place, so reticles drawn from a mesh did not show up.
- **High-power zoom fixed**: the game's own value replaced the mod's zoom the moment you aimed, leaving the view at 35 degrees.
- **Night vision and thermal scopes are skipped again**: the mod recognizes them on SPT 5.0 and leaves them to the game.
- **The reticle follows weapon sway again**: the scope's direction is now read from the new SPT 5.0 scope camera.
- **Zoom settings fixed**: with extra zoom from `Zoom Multiplier` or `Baseline FOV`, the scope keeps its size on screen and only the view inside and the reticle get larger. 1x stays 1x with a lower `Baseline FOV`.
- **Muzzle smoke placement fixed**: at high magnification, smoke comes from the muzzle you see instead of right in front of the eye.
- **Scope trembling while aiming fixed**: the game and the mod no longer set the weapon size to different values every frame.
- **Scope size** (`Largest Scope Size`, default 0.7, 0.4 to 0.9): the lens takes 70% of the screen height and keeps that size at every magnification.
- **Reticle stays centered when zeroing** (on by default): changing the zeroing distance only changes where the bullet hits.
- **Tidier F12**: settings are sorted into 7 groups in plain words. Values extreme enough to break the view can no longer be selected. Saved values are kept.
- **Turning the mod off while aiming** no longer leaves the lens black.
- **Dark lens edge** is drawn again. Change its strength in F12.
- **Fewer small stutters while aiming**: the mod uses less memory while you aim.

Changed in 4.0.0:

- **Ported to SPT 5.0**: features, F12 settings, and per-scope values (`user-data`) are the same as 3.8.1.
- **Two features are missing in this version**: the new game folds the two calculations below into other functions, so the mod cannot hook them. The rest of the magnification-based sway reduction still works.
  - Head bob reduction while aiming
  - BetterSpring sway velocity reduction (the acceleration reduction works)

Changed in 3.8.1:

- **Hand hiding actually works now**: with `Pixel Hole Hides Hands` on, the support hand and glove still showed inside the lens when aiming (reported by the original author). The watch glass on the USEC/BEAR arm model kept the whole arm out of the hiding. Now the arm disappears only inside the lens and keeps its normal lighting outside it (checked in raid and in the hideout shooting range). Only the watch glass is not drawn while aiming.
- **Thin reticle lines no longer break up**: thin strokes such as Vudu's centre cross looked dotted (mostly at 4K with upscaling). The zero-offset reticle position is now snapped to whole screen pixels.
- **Latest upstream fixes**: the parts of the original mod's latest fixes that were missing here (muzzle-flash mesh is no longer cut, etc.) are included.

Changed in 3.8:

- **Vudu vignette size**: the bundled Vudu preset no longer carries its own vignette values (radius 0.27, opacity 1.0). Vudu now follows the global `Scope Effects` vignette (opacity, radius, softness), so its size can be adjusted. Per-scope values you saved yourself (`user-data`) are kept and still take priority.

Changed in 3.7:

- **Mod files moved into the mod folder**: per-scope settings, measured eye/camera distances and used zoom levels are saved in `BepInEx\plugins\PiP-Disabler\user-data\` instead of `BepInEx\config`. The release zip has no such folder, so installing over the old one keeps them. Old `BepInEx\config\PiP-Disabler.*` files are moved there automatically when the game starts. The F12 settings file (`.cfg`) stays in `BepInEx\config` (original author's review).
- **Less snapping on the first aim**: with a new weapon/scope/mount, the eye distance is measured shortly after you aim and the weapon scale used to change in one frame, so the weapon snapped. The correction is now blended in over 0.35 s (original author's review).
- **Vignette hint**: 40 bundled scopes (Vudu and others) have their own vignette values, so the global `Scope Effects` vignette does not apply to them. The F12 description now says to aim with that scope and change it under `3. Per scope settings`.

New in 3.6:

- **Pixel Hole Hides Hands** (on by default, suggested by the original author): with the pixel hole, your own arms, gloves and watch are hidden inside the lens circle too, so a hand or sleeve never covers the view through the scope. Outside the lens they look as usual; first-person arm shadows stay off as in the game.
- **Translations moved to files**: the Korean F12 texts and messages left the code and live in `locales\kr.json`. English is built in; anyone can add a language with a `locales\<game language code>.json` file.
- **Settings Language values**: `Game` (default — the game language's file if there is one, English otherwise) / `English` / a file name (`kr`, ...). The earlier value `Korean` is gone; a cfg that still has it falls back to `Game` (Korean when the game is in Korean).
- The same code was sent to the original author as a pull request (on top of 2.1.0).
- **Same Scope Size On Every Weapon** (on by default): the eyepiece sits at a different distance from the eye on each weapon (rail position, mount), so the same scope looked bigger on one rifle than on another. After you have aimed for a moment the eyepiece distance is measured and the weapon scale is corrected so it sits at `Reference Eye Distance (mm)` (default 170) on every weapon. It is measured once per weapon + scope + mount position and kept in `user-data\eye-distance.txt`. The per-scope weapon scale still applies on top.
- **No reticle jitter with DLSS/FSR**: the per-frame camera jitter the upscaler adds is left out of the reticle position. With DLSS Performance the reticle no longer shakes by 1-3 px.

## Adjusting individual scopes (for example, when the gun looks too large at 20×)

1. Open F12 (BepInEx Configuration Manager) **while aiming through that scope** → check its name/status under **Current scope** at the top of `2. Only the scope you are aiming now`.
   - If it says "원래 방식(PiP)으로 보는 중" (Using original PiP rendering), this mod is bypassed for that scope and the settings below have no effect.
2. Adjust values while aiming to see changes **immediately, with automatic saving**:
   - The scope body blocks the screen at high magnification → lower **Scope size** in `1. Basics` for every scope, or for this one increase **Move the scope away** (default 1).
   - The inside of the scope body (cylinder) is visible in the lens → check that the setting that removes the scope body on screen is on in `7. When something looks wrong`.
   - The reticle is too large or small → adjust **Reticle size**.
   - You want more or less zoom → adjust **Zoom** (1 = original, 2 = double). The scope keeps its size on screen.
   - For finer controls, enable "Advanced settings" at the top right of F12.
3. To reset, bind `Reset this scope key`, then press it while aiming.
4. Your values are saved in `BepInEx\plugins\PiP-Disabler\user-data\scope-settings.json`. They survive mod updates; backing up this file is enough.

## Installation

1. Place the `PiP-Disabler` folder in `<SPT folder>\BepInEx\plugins\`. It should contain:
   - `PiP-Disabler.dll`
   - `custom_mesh_surgery_settings.json` (per-scope settings)
   - `pipdisabler_reticle_shaders.bundle`, `pipdisabler_effect_shaders.bundle`
   - `locales\kr.json` (Korean translation)
2. If you have Sierra's port or an older version, remove its DLL (the same mod must not load twice).
3. In-game, configure it under F12 → `PiP-Disabler`.

**It works together with Fontaine's FOV Fix** (checked with 5.0.1). While you aim with this mod, FOV Fix leaves the field of view and weapon size alone. To keep your normal field of view at 1× without FOV Fix, turn on `1. Basics → No zoom at 1x`.

## Build it yourself (on your PC)

```
dotnet build -c Release
```

- Game references come from the SPT NuGet packages, so no game installation is needed to build (.NET SDK 10 required).
- Release builds create `bin\Release\PiP-Disabler.dll` and `release\PiP-Disabler-4.0.3.zip`. They never copy files into the game automatically.
- Stop the game/server and back up existing files before manually installing the required output. User scope settings remain in `BepInEx\plugins\PiP-Disabler\user-data\scope-settings.json`.
- The file version is 4.0.3.0 and the F12 plugin version is 4.0.3.

## How to report bugs

1. F12 → `PiP-Disabler` → `Debug` → enable `Debug logging`
2. Reproduce the issue in a raid with the affected scope
3. Send `<SPT folder>\BepInEx\LogOutput.log` and the **scope name**.
   - `Bypassing mod for current scope (...)` in the log means the mod intentionally bypassed that scope. The reason is in parentheses.
   - `Thermal/NV auto-bypass match`, `AutoBypassNameContains match`, `Whitelist bypass`, and `Rangefinder bypass` mean the same thing.
   - `[Patcher] Failed to enable ...` and `Scope enter failed` indicate errors; be sure to include them.
4. Turn `Debug logging` off after reporting. Leaving it on produces a large volume of logs.

> Please do not contact the original author about this port (Disclaimer item 3 above).

## Known limitations (same as the original)

- Variable-magnification scopes have limited support.
- Magnification is read from item data (`Zooms`), so it may differ slightly from the original game's lens view.
- Each scope may require body cutting/reticle size adjustments (`custom_mesh_surgery_settings.json`, or adjust the Mesh Surgery settings in F12 and use the save key).

## Original description (English, preserved verbatim)

<details>
<summary>Expand</summary>

Runtime meshcutting combined with FOV zoom (incompatible with Fontaine's FOV fix) to reduce the FPS cost of ADSing with optic scopes.

When ADS, identify if scope is optic or not. If Optic then check if thermal or NVG or variable scope or part of blacklisted scopes. If any of those is true then bypass mod.
Extract reticle, flip the texture horizontally and display it center screen in a command buffer at AfterForwardAlpha to allow compatibility with shaders such as in Borkel's NVG mod.

Set a 4 diameter cutting plane along the scope axis using the lens closest to the camera as the origin (this has to be configured manually for each scope).
The meshcutter cuts through all the meshes that are found between hands and the scope and the resulting meshes are then cached for reusal until end of raid or change of attachment on the weapon.

Once the mesh has been cut, use it to create a mask that hides the reticle when it intersects with scope housing/Weapon mesh.
Set main camera rotation axis aligned with weapon axis to keep aiming consistent and reduce sway.

Magnification is searched for in Template.Zooms to be consistent across scopes, sometimes it may not be the same as the PiP scopes because of BSG Jank.
Calculate FOV by dividing reference FOV (50°) by magnification and then set main cam FOV to that value.

Scaling is done using the ribcage scaling method with some dark magic multipliers and offsets.
When exiting ADS, the lens is made solid black to prevent reticle from flashing.

</details>

## FPS comparison (original screenshots)

![PiP](https://github.com/Fiodorwellfme/PiP-Disabler/blob/main/images/Screenshot%202026-03-07%20173054.png "Picture in Picture Scope")
![PiP-Disabler](https://github.com/Fiodorwellfme/PiP-Disabler/blob/main/images/Screenshot%202026-03-07%20173102.png "PiP-Disabler")
