using System;
using System.Globalization;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace InfoDisplay
{
    /// <summary>
    /// Info Display - a small always-on overlay for The Long Drive (beta) running under TLD RevaMP /
    /// BepInEx 5, showing five rows:
    ///
    ///   Day N       in-game days counted from the day/night cycle; the game itself keeps no day
    ///               count, so this mod counts the cycles it sees and remembers them per world.
    ///   Distance    the km driven, the same number the save screen shows (saveproperties.driven).
    ///   Deaths      the local player's real deaths (fpscontroller.Death2, i.e. after god-mode checks).
    ///   Munkas      Munkas zombies killed (breakablescript with a newAiScript, i.e. the zombie AI).
    ///   Rabbits     rabbits killed (breakablescript with an aiscript that owns a nyulscript).
    ///
    /// The overlay itself is a screen-space TMP canvas driven by one Update: it rebuilds its one
    /// string four times a second, only when a number changed, and never allocates per frame. The
    /// three Harmony patches are bare prefixes (a test and a counter bump). See README for the
    /// performance/memory audit.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "keijqk.infodisplay";
        public const string Name = "Info Display";
        public const string Version = "0.1.2";

        internal static Plugin Instance;

        // Our own log source survives the scene-load wipe of BepInEx's manager object (the game destroys
        // it, and this plugin's UnityEngine.Object with it, on every scene load - see MoreStrength).
        internal static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource(Name);

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<HudPosition> Position;
        internal static ConfigEntry<float> AnchorX;
        internal static ConfigEntry<float> AnchorY;
        internal static ConfigEntry<string> ColorHex;
        internal static ConfigEntry<float> FontSize;
        internal static ConfigEntry<float> Margin;
        internal static ConfigEntry<bool> Outline;
        internal static ConfigEntry<bool> Remember;

        internal static ConfigEntry<bool> ShowDays;
        internal static ConfigEntry<bool> ShowDistance;
        internal static ConfigEntry<bool> ShowDeaths;
        internal static ConfigEntry<bool> ShowMunkas;
        internal static ConfigEntry<bool> ShowRabbits;

        /// <summary>The six presets, plus a free position dragged in the settings card.</summary>
        public enum HudPosition
        {
            TopLeft = 0,
            TopRight = 1,
            BottomLeft = 2,
            BottomRight = 3,
            TopCenter = 4,
            BottomCenter = 5,
            Custom = 6
        }

        // Session counters; State loads/persists them per world.
        internal static long Deaths;
        internal static long MunkasKilled;
        internal static long RabbitsKilled;
        internal static int Day = 1;

        private void Awake()
        {
            Instance = this;

            Enabled = Config.Bind<bool>("General", "Enabled", true,
                "Show the overlay. Turn it off without uninstalling the mod.");

            Position = Config.Bind<HudPosition>("General", "Position", HudPosition.TopLeft,
                "A preset corner, or Custom: drag the preview box in the settings card to place the overlay anywhere.");

            // Only used while Position is Custom; the settings card hides these two rows and writes
            // them from the drag box instead.
            AnchorX = Config.Bind<float>("General", "AnchorX", 0.5f,
                new ConfigDescription("Free position: 0 = left edge, 1 = right edge. Set by dragging the preview box.",
                    new AcceptableValueRange<float>(0f, 1f)));
            AnchorY = Config.Bind<float>("General", "AnchorY", 0.5f,
                new ConfigDescription("Free position: 0 = top edge, 1 = bottom edge. Set by dragging the preview box.",
                    new AcceptableValueRange<float>(0f, 1f)));

            Outline = Config.Bind<bool>("General", "Outline", true,
                "Draw a thin black outline around the letters so they stay readable over a bright sky.");

            Remember = Config.Bind<bool>("General", "Remember", true,
                "Keep the day, death and kill counts for each world between sessions " +
                "(stored in BepInEx/config/InfoDisplay, never in the save).");
            Remember.SettingChanged += (sender, args) => State.RememberChanged();

            ColorHex = Config.Bind<string>("Text", "Color", "#FFFFFF",
                "Text colour as #RRGGBB (or #RRGGBBAA). The three sliders in the settings card write this number.");

            FontSize = Config.Bind<float>("Text", "FontSize", 22f,
                new ConfigDescription("Text size: 8-96 px at 1080p. The overlay scales with the screen.",
                    new AcceptableValueRange<float>(8f, 96f)));

            Margin = Config.Bind<float>("Text", "Margin", 12f,
                new ConfigDescription("Distance from the chosen screen edge: 0-160 px at 1080p.",
                    new AcceptableValueRange<float>(0f, 160f)));

            ShowDays = Config.Bind<bool>("Rows", "ShowDays", true, "Show the day row.");
            ShowDeaths = Config.Bind<bool>("Rows", "ShowDeaths", true, "Show the death row.");
            ShowDistance = Config.Bind<bool>("Rows", "ShowDistance", true, "Show the driven-distance row (km).");
            ShowMunkas = Config.Bind<bool>("Rows", "ShowMunkas", true, "Show the Munkas (zombie) kill row.");
            ShowRabbits = Config.Bind<bool>("Rows", "ShowRabbits", true, "Show the rabbit kill row.");

            Hud.Install();
            Hooks.Patch();
            SettingsUi.Install();
            Log.LogInfo(Name + " " + Version + " loaded");
        }

        // ---------------------------------------------------------------- the text colour

        private static string _parsedText;
        private static Color _parsedColor = Color.white;

        /// <summary>The configured colour, parsed only when the setting text changes.</summary>
        internal static Color ColorValue
        {
            get
            {
                string text = ColorHex.Value;
                if (text != _parsedText)
                {
                    _parsedText = text;
                    _parsedColor = ParseColor(text);
                }
                return _parsedColor;
            }
        }

        internal static string ColorText
        {
            get { return "#" + ColorUtility.ToHtmlStringRGB(ColorValue); }
        }

        /// <summary>Writes #RRGGBB (alpha kept at FF: the sliders have no alpha channel).</summary>
        internal static void SetColor(int r, int g, int b)
        {
            r = r < 0 ? 0 : r > 255 ? 255 : r;
            g = g < 0 ? 0 : g > 255 ? 255 : g;
            b = b < 0 ? 0 : b > 255 ? 255 : b;
            string hex = "#" + r.ToString("X2", CultureInfo.InvariantCulture)
                + g.ToString("X2", CultureInfo.InvariantCulture)
                + b.ToString("X2", CultureInfo.InvariantCulture);
            if (ColorHex.Value != hex) ColorHex.Value = hex;
        }

        /// <summary>#RGB, #RRGGBB or #RRGGBBAA; anything else falls back to white.</summary>
        internal static Color ParseColor(string text)
        {
            if (string.IsNullOrEmpty(text)) return Color.white;
            string s = text.Trim();
            if (s.Length > 0 && s[0] == '#') s = s.Substring(1);
            if (s.Length != 6 && s.Length != 8) return Color.white;
            int r, g, b, a = 255;
            if (!Hex2(s, 0, out r) || !Hex2(s, 2, out g) || !Hex2(s, 4, out b)) return Color.white;
            if (s.Length == 8 && !Hex2(s, 6, out a)) return Color.white;
            return new Color(r / 255f, g / 255f, b / 255f, a / 255f);
        }

        private static bool Hex2(string s, int i, out int value)
        {
            value = 0;
            int hi = HexVal(s[i]);
            int lo = HexVal(s[i + 1]);
            if (hi < 0 || lo < 0) return false;
            value = hi * 16 + lo;
            return true;
        }

        private static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        /// <summary>The settings card's "Reset counters" button: the current world starts again at day 1.</summary>
        internal static void ResetCounters()
        {
            Day = 1;
            Deaths = 0;
            MunkasKilled = 0;
            RabbitsKilled = 0;
            State.ResetNow();
            Log.LogInfo("counters reset for " + State.WorldName);
        }
    }

    /// <summary>
    /// Deaths and kills, as three bare Harmony prefixes (a guard, then a counter bump; nothing
    /// allocated, nothing rewritten).
    ///
    /// Deaths count fpscontroller.Death2, the one real death path: Death() is the god-mode wrapper
    /// and only calls Death2 when the player may die. The local player is checked so another
    /// player's clone in multiplayer is not counted.
    ///
    /// Kills count breakablescript.Break, the health-reached-zero path, rather than the creature's
    /// Die(): loading a save calls Die() on the Munkas that were already dead in it (save_newai.Load),
    /// so a Die() hook would add every corpse again on every load. Break() is never called by a save
    /// load, and its own "destroyed" flag tells a repeat call from the first one.
    /// </summary>
    public static class Hooks
    {
        private static Harmony _harmony;

        internal static void Patch()
        {
            if (_harmony != null) return;
            _harmony = new Harmony(Plugin.Guid);
            _harmony.PatchAll(typeof(Hooks));
        }

        [HarmonyPatch(typeof(fpscontroller), "Death2")]
        [HarmonyPrefix]
        private static void OnPlayerDeath(fpscontroller __instance)
        {
            if (__instance == null) return;
            var game = mainscript.s;
            if (game == null || game.player == null || !ReferenceEquals(game.player, __instance)) return;
            Plugin.Deaths++;
            State.MarkDirtyNow();   // a death is rare; write it before the game can reload a save
        }

        /// <summary>A loaded world's first frame clears the game's load flag: this world is the save it loaded.</summary>
        [HarmonyPatch(typeof(DataFromMenuScript), "SetLoad")]
        [HarmonyPrefix]
        private static void OnSetLoad(DataFromMenuScript __instance, bool _value)
        {
            if (!_value && __instance != null && __instance.load && !string.IsNullOrEmpty(__instance.savefilename))
                State.LoadedSave = System.IO.Path.GetFileName(__instance.savefilename);
        }

        /// <summary>Every menu start (new game, load, join) begins here: no loaded save until a load says so.</summary>
        [HarmonyPatch(typeof(DataFromMenuScript), "ResetStuff")]
        [HarmonyPrefix]
        private static void OnResetStuff()
        {
            State.LoadedSave = null;
        }

        [HarmonyPatch(typeof(newSaveScreenScript), "Save", new[] { typeof(savedata), typeof(Texture2D), typeof(string), typeof(bool) })]
        [HarmonyPostfix]
        private static void OnSave(string _text)
        {
            State.Saved(_text);
        }

        [HarmonyPatch(typeof(newSaveScreenScript), "AutoSave")]
        [HarmonyPrefix]
        private static void BeforeAutoSave()
        {
            SaveIndex.BeforeAutosave();
        }

        [HarmonyPatch(typeof(breakablescript), "Break")]
        [HarmonyPrefix]
        private static void OnBreak(breakablescript __instance)
        {
            if (__instance == null || __instance.destroyed) return;
            if (RevampBreaks.IsPast()) return;          // a past kill TLD RevaMP makes again (a late joiner's corpses)
            if (__instance.newAI != null)              // the Munkas zombie AI
            {
                Plugin.MunkasKilled++;
                State.MarkDirty();
            }
            else if (__instance.AI != null && __instance.AI.nyul != null)   // the rabbit AI
            {
                Plugin.RabbitsKilled++;
                State.MarkDirty();
            }
        }
    }

    /// <summary>
    /// TLD RevaMP's MpApi.BreakIsPast (its multiplayer API 8): true inside Break when RevaMP makes a past break again -
    /// a player who joins late gets every kill made before, as Breaks, so the corpses show up. Those were counted when
    /// they happened, so they must not count again. Read by reflection, like the settings card's RevaMP code: without
    /// RevaMP, or with one before API 8, it is false and every Break counts as before.
    /// </summary>
    internal static class RevampBreaks
    {
        private static PropertyInfo _isPast;
        private static bool _done;

        internal static bool IsPast()
        {
            if (!_done)
            {
                var api = Type.GetType("TLDRevamp.Multiplayer.MpApi, TLDRevamp.Multiplayer", false);
                if (api == null) return false;   // RevaMP not loaded (yet): look again at the next Break
                _done = true;
                _isPast = api.GetProperty("BreakIsPast", BindingFlags.Public | BindingFlags.Static);
            }
            if (_isPast == null) return false;
            try { return (bool)_isPast.GetValue(null, null); }
            catch { return false; }
        }
    }
}
