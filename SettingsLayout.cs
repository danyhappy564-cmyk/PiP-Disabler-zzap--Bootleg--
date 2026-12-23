using System.Collections.Generic;
using BepInEx.Configuration;

namespace PiPDisabler
{
    /// <summary>
    /// The F12 panel: which group a setting is in, in which order, whether it is a basic or an advanced one, and its English
    /// name and text. Translations (locales/*.json) replace the texts. The cfg section/key names are separate and never change,
    /// so saved values survive any rearranging here. A setting that is not listed is not shown.
    /// </summary>
    internal static class SettingsLayout
    {
        internal enum Kind
        {
            Basic,
            Advanced,
            /// <summary>Only does something with the "cut the model" opening, so it is only shown (as advanced) while that is in use.</summary>
            CutOnly
        }

        internal struct Item
        {
            public int Order;
            public Kind Kind;
            public string Group, Name, Text;
        }

        private const Kind Basic = Kind.Basic, Advanced = Kind.Advanced, CutOnly = Kind.CutOnly;

        private static readonly string[] Groups =
        {
            "",
            "1. Basics",
            "2. Only the scope you are aiming now",
            "3. Lens edge and the screen around it",
            "4. Less shaking",
            "5. Distant objects",
            "6. Scopes that do not use this mod",
            "7. When something looks wrong",
        };

        private static readonly Dictionary<string, Item> Items = new Dictionary<string, Item>();

        internal static bool TryGet(ConfigDefinition d, out Item item) => Items.TryGetValue(d.Section + "|" + d.Key, out item);

        private static void Add(string section, string key, int group, Kind kind, string name, string text)
            => Items.Add(section + "|" + key, new Item { Order = 1000 - Items.Count, Kind = kind, Group = Groups[group], Name = name, Text = text });

        static SettingsLayout()
        {
            // 1. Basics
            Add("General", "Mod Enabled", 1, Basic,
                "Turn the mod on",
                "Off = the game's own scopes.");
            Add("General", "Mod Toggle Key", 1, Basic,
                "On/off key",
                "Turns the mod on and off in game.");
            Add("General", "Settings Language", 1, Basic,
                "Language / 설정 언어",
                "Game = follow the game's language. Close and reopen F12 after changing. / 바꾼 뒤 F12 창을 닫았다가 다시 여세요.");
            Add("General", "Largest Scope Size", 1, Basic,
                "Scope size",
                "How much of the screen height the lens takes while aiming. 0.7 = 70%. Larger shows more, smaller shows more of the scope around it.\nIt stays the same when you change the magnification. Scopes that go down to 1x stop at about 65%, and scopes with one magnification may look smaller than this.");
            Add("General", "Same Scope Size On Every Weapon", 1, Basic,
                "Same size on every weapon",
                "The same scope looks equally large on every weapon.");
            Add("General", "Baseline FOV", 1, Basic,
                "Zoom in more with every scope",
                "35 = exactly the magnification of the scope. Lower numbers zoom in more (20 = about 1.8 times more).\n1x does not change. For one scope only, use \"Zoom\" in group 2.");
            Add("General", "Global Reticle Scaling Multiplier", 1, Basic,
                "Reticle size",
                "1 = original size. Higher numbers make it larger.\nThe reticle size in group 2 is multiplied with this.");
            Add("Hacks", "Keep scope centered with zeroing", 1, Basic,
                "Reticle stays centered when zeroing",
                "When you change the zeroing distance, the reticle and the scope stay in the middle of the screen and only the distance the bullet hits at changes.\nOff = the scope moves away from the middle as you zero further.");
            Add("General", "FOV Fix Behaviour", 1, Basic,
                "No zoom at 1x",
                "On = a 1x sight keeps your normal field of view. Off = 1x zooms in a little, like the game does.");
            Add("General", "FOV Animation Duration", 1, Basic,
                "Zoom time (seconds)",
                "How long the view takes to zoom when you start and stop aiming. 0 = at once.");
            Add("General", "Reticle Follows Zoom Multiplier", 1, Advanced,
                "Reticle grows with the zoom",
                "When you change \"Zoom\" in group 2 the reticle grows by the same amount, so its marks keep matching the target. Usually leave it on.");
            Add("General", "Global Scope Scaling Multiplier", 1, Advanced,
                "Hold the weapon further away",
                "Higher numbers move the weapon and the scope away from your eye, so they look smaller. Try \"Scope size\" first.\nThe value in group 2 is multiplied with this.");
            Add("General", "Reference Eye Distance (mm)", 1, Advanced,
                "Distance from eye to scope (mm)",
                "The distance \"Same size on every weapon\" brings every weapon to. Usually leave it.");
            // 2. Only the scope you are aiming now
            Add("Per scope settings", "Current scope", 2, Basic,
                "Current scope",
                "Open F12 while aiming to see the scope's name and whether the mod is used for it. Everything below is saved for this scope only.");
            Add("Per scope settings", "Zoom Multiplier", 2, Basic,
                "Zoom",
                "1 = exactly the magnification of the scope, 2 = twice as much, 0.5 = half, but never wider than 1x. The mouse sensitivity follows. Saved for this scope only.");
            Add("Per scope settings", "Weapon Scale Multiplier", 2, Basic,
                "Move the scope away",
                "1 = as it is. Higher numbers move this scope away so it looks smaller, lower numbers bring it closer. Saved for this scope only.");
            Add("Per scope settings", "Reticle Size Multiplier", 2, Basic,
                "Reticle size",
                "1 = as it is. Higher numbers make it larger. Saved for this scope only.");
            Add("Per scope settings", "DeleteCustomMeshSurgerySettingsKey", 2, Basic,
                "Reset this scope key",
                "Press while aiming to delete everything saved for this scope.");
            Add("Per scope settings", "Cut Width Multiplier", 2, Advanced,
                "Lens opening width",
                "1 = exactly the lens. If the inside of the scope shows at the edge of the lens use about 1.05, if the rim looks cut off use about 0.95. Saved for this scope only.");
            Add("Per scope settings", "Vignette Opacity", 2, Advanced,
                "Dark lens edge - strength",
                "0 = use the value from group 3. Saved for this scope only.");
            Add("Per scope settings", "Vignette Radius", 2, Advanced,
                "Dark lens edge - where it starts",
                "0 = use the value from group 3. Smaller = it gets dark closer to the middle. Saved for this scope only.");
            Add("Per scope settings", "Vignette Softness", 2, Advanced,
                "Dark lens edge - softness",
                "0 = use the value from group 3. Saved for this scope only.");
            Add("Per scope settings", "Reticle Size", 2, Advanced,
                "Reticle base size",
                "Use \"Reticle size\" above instead. Usually leave it.\nDoes nothing on scopes that have the two sizes below.");
            Add("Per scope settings", "Variable Reticle Minimum Size", 2, Advanced,
                "Reticle size - lowest magnification",
                "Only for scopes whose reticle changes with the magnification. Used when this and the next value are above 0. Usually leave it.");
            Add("Per scope settings", "Variable Reticle Maximum Size", 2, Advanced,
                "Reticle size - highest magnification",
                "Used when this and the value above are above 0. Usually leave it.");
            Add("Per scope settings", "Visual Recoil Compensation", 2, Advanced,
                "Reticle drift while shooting",
                "0 = off. If the reticle drifts from the lens while shooting, change it a little (below 0 = the other way). Saved for this scope only.");
            Add("Per scope settings", "Use Manual Cut Shape", 2, CutOnly,
                "Set the opening by hand",
                "On = this scope uses the \"Opening\" values below. Off = automatic. Saved for this scope only.");
            Add("Per scope settings", "CutLength", 2, CutOnly,
                "Opening - depth",
                "If you see a black tube inside the lens, raise it. Saved for this scope only.");
            Add("Per scope settings", "CutStartOffset", 2, CutOnly,
                "Opening - start",
                "If the scope body is in the way right in front of your eye, raise it. Saved for this scope only.");
            Add("Per scope settings", "NearPreserveDepth", 2, CutOnly,
                "Opening - rim to keep",
                "How much of the rim near the eye is kept. 0 = none. Saved for this scope only.");
            Add("Per scope settings", "Plane1Radius", 2, CutOnly,
                "Opening - size at the eye",
                "The opening is a funnel that gets wider towards the front. This is its size at the eye. Saved for this scope only.");
            Add("Per scope settings", "Plane2Position", 2, CutOnly,
                "Opening - middle 1 position",
                "0 = eye end, 1 = front end. Saved for this scope only.");
            Add("Per scope settings", "Plane2Radius", 2, CutOnly,
                "Opening - middle 1 size",
                "Saved for this scope only.");
            Add("Per scope settings", "Plane3Position", 2, CutOnly,
                "Opening - middle 2 position",
                "0 = eye end, 1 = front end. Saved for this scope only.");
            Add("Per scope settings", "Plane3Radius", 2, CutOnly,
                "Opening - middle 2 size",
                "Saved for this scope only.");
            Add("Per scope settings", "Plane4Position", 2, CutOnly,
                "Opening - front position",
                "Normally 1. Saved for this scope only.");
            Add("Per scope settings", "Plane4Radius", 2, CutOnly,
                "Opening - front size",
                "Saved for this scope only.");
            Add("Per scope settings", "PlaneOffsetMeters", 2, CutOnly,
                "Opening - move all",
                "Change it only a little. Saved for this scope only.");
            Add("Per scope settings", "Plane1OffsetMeters", 2, CutOnly,
                "Opening - move the eye end",
                "Change it only a little. Saved for this scope only.");
            Add("Per scope settings", "ExpandSearchToWeaponRoot", 2, CutOnly,
                "Opening - also through weapon parts",
                "On = weapon parts in front of the lens are opened too. Saved for this scope only.");
            // 3. Lens edge and the screen around it
            Add("Scope Effects", "Vignette", 3, Basic,
                "Dark lens edge",
                "Darkens the edge of the lens like a real scope.");
            Add("Scope Effects", "Vignette Opacity", 3, Basic,
                "Dark lens edge - strength",
                "0 = invisible, 1 = fully black.\nSome scopes have their own value; change those in group 2 (advanced).");
            Add("Scope Effects", "Vignette Radius", 3, Advanced,
                "Dark lens edge - where it starts",
                "Smaller = it gets dark closer to the middle.");
            Add("Scope Effects", "Vignette Softness", 3, Advanced,
                "Dark lens edge - softness",
                "0 = a sharp line, 1 = gradual.");
            Add("General", "Depth of field", 3, Basic,
                "Blur around the scope",
                "Blurs the screen around the scope while aiming.");
            Add("Scope Effects", "Depth of field Blur Radius", 3, Basic,
                "Blur around the scope - strength",
                "Higher numbers blur more.");
            Add("Scope Effects", "Depth of field Blur Darkening", 3, Basic,
                "Blur around the scope - darkness",
                "How much darker the blurred part gets. 0 = not darker.");
            Add("Scope Effects", "Depth of field Blur Opacity", 3, Advanced,
                "Blur around the scope - mix",
                "0 = no blur, 1 = full.");
            Add("Scope Effects", "Depth of field Blur Iterations", 3, Advanced,
                "Blur around the scope - quality",
                "Higher numbers look finer but cost a little more.");
            Add("Scope Effects", "Depth of field Blur Downsample", 3, Advanced,
                "Blur around the scope - lighter",
                "Higher numbers are faster but look rougher.");
            Add("Scope Effects", "Depth of field Blur Radial Gate", 3, Advanced,
                "No blur close to the scope",
                "On = the blur starts a little away from the scope.");
            Add("Scope Effects", "Depth of field Blur Radial Gate Start", 3, Advanced,
                "No blur close to the scope - distance",
                "How many lens sizes away the blur starts.");
            Add("Scope Effects", "Depth of field Blur Radial Gate Softness", 3, Advanced,
                "No blur close to the scope - softness",
                "Higher numbers make the blur start more gradually.");
            Add("General", "NVG Lens Blur", 3, Basic,
                "Slight lens blur with night vision",
                "With night vision goggles on, the view in the lens is slightly blurred, like in reality.");
            Add("Scope Effects", "NVG Lens Blur Multiplier", 3, Advanced,
                "Lens blur with night vision - strength",
                "Higher numbers blur more.");
            Add("Scope Effects", "Scope Shadow", 3, Advanced,
                "Black screen around the lens",
                "Covers everything outside the lens in black.");
            Add("Scope Effects", "ScopeShadow Opacity", 3, Advanced,
                "Black screen around the lens - strength",
                "0 = invisible, 1 = fully black.");
            Add("Scope Effects", "ScopeShadow Persist On Unscope", 3, Advanced,
                "Keep the black screen a moment after aiming",
                "Try it if the screen flashes with a zoom time of 0.");
            // 4. Less shaking
            Add("Hacks", "Scale Sway With Camera FOV", 4, Basic,
                "Less weapon sway when zoomed in",
                "High magnification makes sway look larger; this takes it back.");
            Add("Hacks", "Sway Modifier", 4, Basic,
                "Less weapon sway when zoomed in - strength",
                "Higher numbers reduce it more.");
            Add("Hacks", "Aim Walk Sway Reduction (%)", 4, Basic,
                "Less bobbing while walking (%)",
                "Reduces how much the view bobs when you walk while aiming. 0 = as it is, 100 = none. Breathing and recoil stay.");
            Add("Hacks", "Head Bob Reduction Also When Not Aiming", 4, Basic,
                "Less bobbing also when not aiming",
                "On = the value above is used all the time.");
            Add("Hacks", "Suppress Fire Mode Switch Movement", 4, Basic,
                "No movement when switching fire mode",
                "Skips the hand movement; the fire mode still changes.");
            Add("Hacks", "Suppress Magnification Switch Movement", 4, Basic,
                "No movement when changing magnification",
                "Skips the hand movement; the magnification still changes.");
            Add("Hacks", "Force Recoil Return To Zero", 4, Advanced,
                "Weapon returns exactly after shooting",
                "Off = the reticle may stay slightly off after shooting. Usually leave it on.");
            // 5. Distant objects
            Add("Graphics", "Auto LOD bias multiplier", 5, Basic,
                "Detail of distant objects",
                "How detailed distant objects are while aiming. Higher magnification adds detail by itself. Higher numbers cost frames.");
            Add("Graphics", "Keep scoped LOD Bias until inventory is opened", 5, Basic,
                "Keep the detail after aiming",
                "Turn it on if distant objects visibly change every time you aim. Opening the inventory resets it.");
            Add("Graphics", "Manual LOD Bias", 5, Advanced,
                "Detail of distant objects - fixed value",
                "0 = automatic (the value above). Above 0 = always this value, whatever the magnification.");
            // 6. Scopes that do not use this mod
            Add("General", "Scope Blacklist Toggle Entry Key", 6, Basic,
                "Exclude/include this scope key",
                "Press while aiming: that scope uses the game's own view. Press again to undo.");
            Add("General", "Scope Blacklist Names", 6, Basic,
                "Excluded scopes",
                "Scopes excluded with the key above. Delete a name to use the mod for it again.");
            Add("General", "Auto Disable For NV/Thermals", 6, Basic,
                "Exclude thermal and night scopes",
                "Off = thermal and night scopes show no picture. Leave it on.");
            Add("General", "Scope Whitelist Toggle Entry Key", 6, Advanced,
                "Only this scope key",
                "Press while aiming to add it to the list below. With anything on the list, the mod is used for those scopes only.");
            Add("General", "Scope Whitelist Names", 6, Advanced,
                "Only these scopes",
                "Empty = every scope.");
            Add("General", "Auto Bypass Name Contains", 6, Advanced,
                "Scopes excluded from the start",
                "Names of scopes this mod cannot show because of their shape. Usually leave it.");
            // 7. When something looks wrong
            Add("Hacks", "Bypass during reload", 7, Basic,
                "Pause while reloading",
                "Leave it on if the scope looks odd while reloading.");
            Add("General", "Pixel Hole Hides Hands", 7, Basic,
                "Hide hands in front of the lens",
                "Hands and sleeves do not show inside the lens. Applies from the next aim.");
            Add("General", "Pixel Hole", 7, Advanced,
                "Remove the scope body inside the lens: on screen",
                "Leave it on. Turn it off only if the whole scope disappears or its rim smears. Off = the older way that cuts the scope model. Parts of the weapon and the mount stay visible inside the lens then. Its settings then appear under advanced (close and reopen F12).");
            Add("Debug", "Debug logging", 7, Basic,
                "Detailed log",
                "Only for tracking down a problem. It is written to BepInEx\\LogOutput.log.");
            Add("Hacks", "Reload Bypass Modifier", 7, Advanced,
                "Pause while reloading - shorter",
                "Higher numbers make the pause shorter. Usually leave it.");
            Add("Hacks", "Bypass During Stance Transitions", 7, Advanced,
                "Pause while changing stance",
                "Keeps the scope from looking odd while you crouch or go prone. Usually leave it.");
            Add("Hacks", "ADS Scope Alignment Angle Tolerance", 7, Advanced,
                "Wait until the scope lines up (degrees)",
                "Right after sprinting or changing stance, the zoom starts once the scope is lined up this closely. Higher numbers wait less. Usually leave it.");
            Add("Hacks", "Post Sprint ADS Gate Duration", 7, Advanced,
                "Wait after sprinting (seconds)",
                "The wait above is used for this long after sprinting. Usually leave it.");
            Add("Hacks", "Post Stance ADS Gate Duration", 7, Advanced,
                "Wait after changing stance (seconds)",
                "The wait above is used for this long after changing stance. Usually leave it.");
            Add("General", "Re-cut Hole Key", 7, CutOnly,
                "Redo the opening key",
                "Press while aiming to fit the opening to the current view again.");
            Add("General", "Automatic Cut Shape", 7, CutOnly,
                "Fit the opening automatically",
                "Off = every scope uses the values set by hand. Usually leave it on.");
            Add("General", "Re-cut Hole Every Aim", 7, CutOnly,
                "Redo the opening on every aim",
                "Usually leave it on.");
            Add("General", "Pre-cut Held Scope", 7, CutOnly,
                "Prepare the opening of the held weapon",
                "Avoids a hitch on the first aim. Usually leave it on.");
            Add("General", "Hole Off-axis Margin (mm)", 7, CutOnly,
                "Opening margin (mm)",
                "If the inside of the scope shows at the edge of the lens while moving or shooting, raise it.");
            Add("Debug", "DebugShowHousingMask", 7, Advanced,
                "Check: paint the lens red",
                "Paints what the mod takes for the lens in red.");
            Add("Debug", "DebugShowScopeShadowMask", 7, Advanced,
                "Check: paint the black screen green",
                "Only with \"Black screen around the lens\" on.");
        }
    }
}
