using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;

using UnityEngine;

namespace PiPDisabler
{
    /// <summary>
    /// Translations for the F12 (Configuration Manager) panel and the on-screen messages.
    /// English is built in (the cfg names/descriptions and the English text in the code).
    /// Other languages are plain JSON files in BepInEx/plugins/PiP-Disabler/locales/&lt;code&gt;.json,
    /// named after the game's language code (en, ru, kr, ch, ge, fr, ...), so players can add one.
    /// Only the displayed text changes (ConfigurationManagerAttributes.DispName/Category/Description);
    /// the cfg section/key names stay English so existing user settings are kept.
    ///
    /// File format:
    /// {
    ///   "settings": { "Section|Key": { "category": "...", "name": "...", "description": "..." } },
    ///   "messages": { "message.key": "text with {0} placeholders" }
    /// }
    /// Missing entries fall back to English.
    /// </summary>
    internal static class Localization
    {
        internal const string GameOption = "Game";
        internal const string EnglishOption = "English";

        private struct Text
        {
            public string Category, Name, Desc;
        }

        private static string _loadedCode;
        private static Dictionary<string, Text> _settings;
        private static Dictionary<string, string> _messages;

        private static string K(string section, string key) => section + "|" + key;

        internal static string LocalesDir
        {
            get
            {
                string dll = typeof(PiPDisablerPlugin).Assembly.Location;
                string dir = string.IsNullOrEmpty(dll) ? Path.Combine(BepInEx.Paths.PluginPath, "PiP-Disabler") : Path.GetDirectoryName(dll);
                return Path.Combine(dir, "locales");
            }
        }

        /// <summary>Language files found next to the DLL (file names without .json).</summary>
        internal static string[] AvailableCodes()
        {
            var list = new List<string>();
            try
            {
                if (Directory.Exists(LocalesDir))
                    foreach (var f in Directory.GetFiles(LocalesDir, "*.json"))
                        list.Add(Path.GetFileNameWithoutExtension(f));
            }
            catch { }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list.ToArray();
        }

        /// <summary>The language code the "Settings Language" option resolves to; null = English.</summary>
        internal static string ResolveCode()
        {
            string v = Settings.Language?.Value;
            if (string.IsNullOrEmpty(v) || v.Equals(EnglishOption, StringComparison.OrdinalIgnoreCase)) return null;
            if (v.Equals(GameOption, StringComparison.OrdinalIgnoreCase)) v = GameLanguageCode();
            if (string.IsNullOrEmpty(v) || v.Equals("en", StringComparison.OrdinalIgnoreCase)) return null;
            return v;
        }

        private static string GameLanguageCode()
        {
            try
            {
                if (Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instantiated)
                    return Comfort.Common.Singleton<EFT.Settings.SettingsManager>.Instance.Game.Settings.Language.Value;
            }
            catch { }
            return null;
        }

        private static void EnsureLoaded(string code)
        {
            if (code == _loadedCode && (code == null || _settings != null)) return;
            _loadedCode = code;
            _settings = null;
            _messages = null;
            if (code == null) return;

            string path = Path.Combine(LocalesDir, code + ".json");
            if (!File.Exists(path)) return;
            try
            {
                // System.Text.Json: the game's Newtonsoft here works on game objects, not on plain text files.
                using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
                var root = document.RootElement;
                _settings = new Dictionary<string, Text>();
                _messages = new Dictionary<string, string>();
                static string Str(System.Text.Json.JsonElement o, string name)
                    => o.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
                if (root.TryGetProperty("settings", out var s) && s.ValueKind == System.Text.Json.JsonValueKind.Object)
                    foreach (var p in s.EnumerateObject())
                        if (p.Value.ValueKind == System.Text.Json.JsonValueKind.Object)
                            _settings[p.Name] = new Text
                            {
                                Category = Str(p.Value, "category"),
                                Name = Str(p.Value, "name"),
                                Desc = Str(p.Value, "description"),
                            };
                if (root.TryGetProperty("messages", out var m) && m.ValueKind == System.Text.Json.JsonValueKind.Object)
                    foreach (var p in m.EnumerateObject())
                        _messages[p.Name] = p.Value.ValueKind == System.Text.Json.JsonValueKind.String ? p.Value.GetString() : p.Value.ToString();
                PiPDisablerPlugin.LogSource?.LogInfo($"Language file loaded: {path} ({_settings.Count} settings, {_messages.Count} messages)");
            }
            catch (Exception e)
            {
                _settings = null;
                _messages = null;
                PiPDisablerPlugin.LogSource?.LogWarning($"Language file {path} could not be read, using English: {e.Message}");
            }
        }

        /// <summary>Message text: the translation for <paramref name="key"/>, or the English text. {0}.. are filled with args.</summary>
        internal static string T(string key, string english, params object[] args)
        {
            EnsureLoaded(ResolveCode());
            string text = english;
            if (_messages != null && _messages.TryGetValue(key, out var tr) && !string.IsNullOrEmpty(tr))
                text = tr;
            if (args == null || args.Length == 0) return text;
            try { return string.Format(text, args); }
            catch (FormatException)
            {
                try { return string.Format(english, args); } catch (FormatException) { return english; }
            }
        }

        public static void Apply(IEnumerable<ConfigEntryBase> entries)
        {
            EnsureLoaded(ResolveCode());
            foreach (var entry in entries)
            {
                if (entry?.Definition == null || entry.Description == null) continue;
                string key = K(entry.Definition.Section, entry.Definition.Key);

                var tags = entry.Description.Tags;
                ConfigurationManagerAttributes attributes = null;
                if (tags != null)
                {
                    foreach (var tag in tags)
                    {
                        attributes = tag as ConfigurationManagerAttributes;
                        if (attributes != null) break;
                    }
                }
                if (attributes == null) continue;

                if (!SettingsLayout.TryGet(entry.Definition, out var item))
                {
                    attributes.Browsable = false;
                    continue;
                }
                attributes.Browsable = item.Kind != SettingsLayout.Kind.CutOnly || !Settings.PixelHoleMode.Value;
                attributes.IsAdvanced = item.Kind != SettingsLayout.Kind.Basic;
                attributes.Order = item.Order;

                Text text = default;
                _settings?.TryGetValue(key, out text);
                attributes.DispName = string.IsNullOrEmpty(text.Name) ? item.Name : text.Name;
                attributes.Category = string.IsNullOrEmpty(text.Category) ? item.Group : text.Category;
                attributes.Description = string.IsNullOrEmpty(text.Desc) ? item.Text : text.Desc;
            }
        }

        // The game's settings are not loaded yet when the plugin starts, and the player can change the
        // language in game: re-apply the F12 texts when the language the "Game" option resolves to changes.
        private static string _appliedCode = "\u0000";
        private static float _nextCheck;
        internal static void Tick()
        {
            if (Settings.Language == null || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 2f;
            string code = ResolveCode();
            if (code == _appliedCode) return;
            _appliedCode = code;
            Apply(Settings.ConfigEntries);
        }
    }
}
