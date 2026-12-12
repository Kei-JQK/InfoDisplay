using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InfoDisplayTest
{
    /// <summary>
    /// Not shipped. Two runs, chosen by BepInEx/InfoDisplayTest.mode:
    ///
    ///   full    opens the RevaMP settings card, works its controls, loads the TEST save, screenshots
    ///           the overlay, measures the GC and the frame time with the overlay on and off, kills a
    ///           rabbit and a Munkas through the real Break() path, rolls the day cycle over and
    ///           reloads the save.
    ///   verify  starts from the state the full run left in BepInEx/config/InfoDisplay: checks the
    ///           counts survived the restart, the distance row, all six positions, the menu hiding,
    ///           the row toggles, the death counter and the Reset counters button.
    /// </summary>
    [BepInPlugin("keijqk.infodisplay.test", "Info Display Test", "0.1.1")]
    public class TestPlugin : BaseUnityPlugin
    {
        private void Awake()
        {
            var go = new GameObject("InfoDisplayTest");
            go.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<TestRunner>();
            Logger.LogInfo("test harness armed");
        }
    }

    public class TestRunner : MonoBehaviour
    {
        private const string ModId = "keijqk.infodisplay";

        private float _t;
        private int _stage;
        private float _at;
        private string _shotDir;
        private string _mode = "full";
        private bool _started;
        private Assembly _mod;
        private Type _plugin;

        private bool _measuring;
        private int _measFrames;
        private double _measMs;
        private long _measMemStart;
        private int _measCollections;
        private string _measLabel;

        private readonly List<object[]> _queue = new List<object[]>();
        private Action _whenWorldReady;
        private float _whenWorldAfter;

        private void Start()
        {
            string dir = Path.Combine(Paths.BepInExRootPath, "InfoDisplayTest");
            Directory.CreateDirectory(dir);
            _shotDir = Path.Combine(dir, "shots");
            Directory.CreateDirectory(_shotDir);
            string modeFile = Path.Combine(Paths.BepInExRootPath, "InfoDisplayTest.mode");
            if (File.Exists(modeFile)) _mode = File.ReadAllText(modeFile).Trim();
            _mod = Assembly.Load("InfoDisplay");
            _plugin = _mod.GetType("InfoDisplay.Plugin", true);
            Log("start, mode=" + _mode);
        }

        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_measuring) { _measFrames++; _measMs += Time.unscaledDeltaTime * 1000.0; }
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                if (_t < (float)_queue[i][0]) continue;
                var action = (Action)_queue[i][1];
                _queue.RemoveAt(i);
                try { action(); } catch (Exception e) { Log("queued action failed: " + e); }
            }
            if (!_started)
            {
                if (_t < 5f) return;
                _started = true;
                Log("main menu: " + MenuState());
                Shot("00-main-menu");
                if (_mode == "verify") BeginVerify();
                else if (_mode == "shots") BeginShots();
                else if (_mode == "cards") BeginCards();
                else if (_mode == "hero") BeginHero();
                else if (_mode == "seed") BeginSeed();
                else BeginFull();
                return;
            }
            if (_whenWorldReady != null && _t >= _whenWorldAfter && WorldUp())
            {
                var action = _whenWorldReady;
                _whenWorldReady = null;
                try { action(); } catch (Exception e) { Log("world-ready action failed: " + e); }
            }
            if (_mode == "verify") VerifyStages();
            else if (_mode == "shots") ShotsStages();
            else if (_mode == "cards") CardsStages();
            else if (_mode == "hero") HeroStages();
            else if (_mode == "seed") SeedStages();
            else FullStages();
        }

        // ================================================================ run 1: everything

        private void BeginFull()
        {
            _stage = 0;
            _at = _t;
        }

        private void FullStages()
        {
            switch (_stage)
            {
                case 0:
                    if (_t - _at < 1f) return;
                    Next(1);
                    OpenSettingsCard();
                    Shot("01-settings-default");
                    break;

                case 1:
                    if (_t - _at < 1.5f) return;
                    Next(2);
                    PressButton("Position", "Bottom right");
                    SetConfig("ColorHex", "#FFDD44");
                    SetConfig("FontSize", 30f);
                    SetConfig("Margin", 40f);
                    Log("settings after position+colour+size:\n" + SettingsView(null));
                    Shot("02-settings-changed");
                    break;

                case 2:
                    if (_t - _at < 1.5f) return;
                    Next(3);
                    DragSliders();
                    Log("settings after slider drags:\n" + SettingsView(null));
                    Shot("03-settings-sliders");
                    DumpControls();
                    break;

                case 3:
                    if (_t - _at < 1.5f) return;
                    Next(4);
                    CloseSettings();
                    LoadTest();
                    break;

                case 4:
                    if (!WorldUp() || _t - _at < 4f) return;
                    Next(5);
                    Log("world: " + WorldLine());
                    Log("cycle: " + CycleLine());
                    Log("creatures: " + CreaturesLine());
                    Log("hud: " + HudState());
                    Shot("04-world-bottom-right");
                    SetConfig("Enabled", false);
                    break;

                case 5:
                    if (_t - _at < 0.8f) return;
                    Next(6);
                    BeginMeasure("overlay off (idle)");
                    break;

                case 6:
                    if (_t - _at < 5f) return;
                    Next(7);
                    EndMeasure();
                    SetConfig("Enabled", true);
                    BeginMeasure("overlay on (idle)");
                    break;

                case 7:
                    if (_t - _at < 5f) return;
                    Next(8);
                    EndMeasure();
                    SetConfig("ColorHex", "#FFFFFF");
                    SetConfig("FontSize", 26f);
                    SetConfig("Margin", 20f);
                    SetConfig("Position", Pos("TopLeft"));
                    break;

                case 8:
                    if (_t - _at < 1f) return;
                    Next(9);
                    Shot("05-world-top-left");
                    SetConfig("Position", Pos("TopCenter"));
                    break;

                case 9:
                    if (_t - _at < 0.8f) return;
                    Next(10);
                    Shot("06-world-top-centre");
                    SetConfig("Position", Pos("BottomCenter"));
                    break;

                case 10:
                    if (_t - _at < 0.8f) return;
                    Next(11);
                    Shot("07-world-bottom-centre");
                    SetConfig("Position", Pos("BottomRight"));
                    break;

                case 11:
                    if (_t - _at < 0.8f) return;
                    Next(12);
                    Shot("08-world-bottom-right");
                    SetConfig("Position", Pos("TopLeft"));
                    KillTest();
                    break;

                case 12:
                    if (_t - _at < 1f) return;
                    Next(13);
                    DayTest();
                    break;

                case 13:
                    if (_t - _at < 3.5f) return;
                    Next(14);
                    LogCounters("before reload");
                    LogStateFile();
                    LoadTest();
                    break;

                case 14:
                    if (!WorldUp() || _t - _at < 5f) return;
                    Next(15);
                    Log("world after reload: " + WorldLine());
                    Log("hud after reload: " + HudState());
                    LogCounters("after reload");
                    LogStateFile();
                    CheckHudObjects();
                    CheckPatches();
                    Shot("09-world-after-reload");
                    break;

                case 15:
                    if (_t - _at < 1f) return;
                    _stage = 99;
                    Log("done");
                    Application.Quit();
                    break;
            }
        }

        // ================================================================ run 2: verify

        private void BeginVerify()
        {
            LoadTest();
            _stage = 0;
            _at = _t;
        }

        private void VerifyStages()
        {
            if (_stage != 0) return;
            if (!WorldUp() || _t - _at < 6f) return;
            _stage = 1;
            BeginVerifySequence();
        }

        /// <summary>One sequential chain: every step waits for the one before it before it runs.</summary>
        private void BeginVerifySequence()
        {
            float d = 0f;

            d += 0.5f;
            After(d, delegate { Log("persisted from the last session: " + Counters()); Log("state:\n" + StateText()); });

            // the real pause menu, opened the way Escape opens it
            d += 0.5f; After(d, delegate { PauseMenu(); });
            d += 1.5f; After(d, delegate { Log("pause menu open: " + MenuState() + " hud=" + HudState()); Shot("20-pause-menu"); });
            d += 0.5f; After(d, delegate { PauseMenu(); });
            d += 1.5f; After(d, delegate { Log("pause menu closed: " + MenuState() + " hud=" + HudState()); Shot("21-after-pause"); });

            // the distance row, from the save's own number
            d += 0.5f; After(d, delegate { SetDriven(12.34f); });
            d += 0.8f; After(d, delegate { Log("distance: " + HudState()); Shot("22-distance"); });

            // six positions, each with the overlay off (a baseline) and on
            var names = new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight", "TopCenter", "BottomCenter" };
            var labels = new[] { "top-left", "top-right", "bottom-left", "bottom-right", "top-centre", "bottom-centre" };
            for (int i = 0; i < names.Length; i++)
            {
                string label = labels[i];
                object value = Pos(names[i]);
                d += 0.1f; After(d, delegate { SetConfig("Enabled", false); });
                d += 0.5f; After(d, delegate { Shot("23-pos-" + label + "-off"); });
                d += 0.5f; After(d, delegate { SetConfig("Position", value); SetConfig("Enabled", true); });
                d += 0.5f; After(d, delegate { Log("position " + label + ": " + HudState()); Shot("24-pos-" + label + "-on"); });
            }
            d += 0.2f; After(d, delegate { SetConfig("Position", Pos("TopLeft")); SetConfig("Enabled", true); });

            // a free position, the way the drag box writes it
            d += 0.5f; After(d, delegate { SetConfig("Position", Pos("Custom")); SetConfig("AnchorX", 0.25f); SetConfig("AnchorY", 0.35f); });
            d += 0.6f; After(d, delegate { Log("custom position: " + HudState() + " inside=" + HudInsideScreen()); Shot("27-custom"); });

            // the corners must still keep the whole block on screen, at the biggest font too
            d += 0.5f; After(d, delegate { SetConfig("AnchorX", 0f); SetConfig("AnchorY", 0f); });
            d += 0.7f; After(d, delegate { Log("custom 0,0: " + HudState() + " inside=" + HudInsideScreen()); });
            d += 0.4f; After(d, delegate { SetConfig("AnchorX", 1f); SetConfig("AnchorY", 1f); SetConfig("FontSize", 60f); });
            d += 0.9f; After(d, delegate { Log("custom 1,1 font 60: " + HudState() + " inside=" + HudInsideScreen()); Shot("28-custom-corner-large"); });
            d += 0.4f; After(d, delegate { SetConfig("FontSize", 22f); SetConfig("AnchorX", 0.25f); SetConfig("AnchorY", 0.35f); });
            d += 0.5f; After(d, delegate { SetConfig("Position", Pos("TopLeft")); });

            // a row off and on again
            d += 0.5f; After(d, delegate { SetConfig("ShowMunkas", false); });
            d += 0.6f; After(d, delegate { Log("munkas row off: " + HudState()); Shot("25-rows-off"); });
            d += 0.7f; After(d, delegate { SetConfig("ShowMunkas", true); });

            // the outline copies, a count of the active ones
            d += 0.6f; After(d, delegate { SetConfig("Outline", false); });
            d += 0.6f; After(d, delegate { Log("outline off: " + OutlineState()); });
            d += 0.6f; After(d, delegate { SetConfig("Outline", true); });
            d += 0.6f; After(d, delegate { Log("outline on: " + OutlineState()); });

            // the death counter, through the patch's own method
            d += 0.8f; After(d, delegate { DeathTest(); });
            // the settings card's Reset counters button
            d += 1f; After(d, delegate { ResetTest(); });
            d += 1.5f; After(d, delegate
            {
                Log("after reset: " + Counters());
                Log("state:\n" + StateText());
                Log("hud after reset: " + HudState());
                CloseSettings();
            });

            // ten seconds with the overlay, ten without
            d += 1.5f; After(d, delegate { BeginMeasure("overlay on (idle)"); });
            d += 10f; After(d, delegate { EndMeasure(); SetConfig("Enabled", false); });
            d += 0.5f; After(d, delegate { BeginMeasure("overlay off (idle)"); });
            d += 10f; After(d, delegate { EndMeasure(); SetConfig("Enabled", true); });

            // the counters must survive a reload
            d += 1f; After(d, delegate { LogCounters("before the last reload"); LoadTest(); });
            d += 3f; After(d, delegate { WhenWorldUp(4f, delegate
            {
                Log("after the last reload: " + Counters());
                Log("hud: " + HudState());
                CheckHudObjects();
                CheckPatches();
                Shot("26-after-reset-reload");
                After(1f, delegate { Log("done"); Application.Quit(); });
            }); });
        }

        // ================================================================ run 3: screenshots in a colour no scenery has

        // ================================================================ run 4: the settings card from the main menu

        private void BeginCards()
        {
            float d = 0.5f;
            After(d, delegate { Log("main menu before the card: " + MenuState()); OpenModsList(); });
            d += 1.2f; After(d, delegate { Shot("39-mod-list"); });
            d += 0.5f; After(d, delegate { OpenSettingsCard(); });
            d += 1.2f; After(d, delegate { Shot("40-card-top"); Log("card state: " + CardState()); });
            d += 0.6f; After(d, delegate { PressButton("Position", "Bottom right"); ScrollCard(0f); });
            d += 1.0f; After(d, delegate { Shot("41-card-text-default"); DumpCardColours(); });
            d += 0.6f; After(d, delegate
            {
                SetConfig("FontSize", 34f);
                SetConfig("ColorHex", "#FF7A28");
                SetConfig("Margin", 28f);
            });
            d += 0.9f; After(d, delegate { Shot("42-card-text-changed"); DumpCardColours(); Log("card state: " + CardState()); });
            d += 0.8f; After(d, delegate { ScrollCard(1f); });
            d += 0.6f; After(d, delegate { Shot("43-card-top-after"); });
            d += 0.6f; After(d, delegate { DragPreview(0.30f, 0.35f); });
            d += 0.8f; After(d, delegate { Log("after dragging the preview: " + PositionConfig()); Shot("44-card-dragged"); });
            d += 0.4f; After(d, delegate { DragPreview(0f, 0f); });
            d += 0.6f; After(d, delegate { Log("drag to the top-left corner: " + PositionConfig() + " chipInside=" + ChipInsidePreview()); });
            d += 0.4f; After(d, delegate { DragPreview(1f, 1f); });
            d += 0.6f; After(d, delegate { Log("drag to the bottom-right corner: " + PositionConfig() + " chipInside=" + ChipInsidePreview()); Shot("46-card-clamped"); });
            d += 0.8f; After(d, delegate { OpenOtherCard("keijqk.morestrength"); });
            d += 1.0f; After(d, delegate { Log("other mod's card: reset button present=" + HasResetButton() + " (must be false)"); });
            d += 0.8f; After(d, delegate { OpenSettingsCard(); });
            d += 1.0f; After(d, delegate { Log("back on our card: reset button present=" + HasResetButton() + " (must be true); anchors hidden=" + AnchorsHidden()); Shot("45-card-return"); });
            d += 0.8f; After(d, delegate { Log("done cards"); Application.Quit(); });
        }

        // ================================================================ run 6: the seed fallback

        private void BeginSeed()
        {
            LoadTest();
            _stage = 0;
            _at = _t;
        }

        private void SeedStages()
        {
            if (_stage != 0) return;
            if (!WorldUp() || _t - _at < 6f) return;
            _stage = 1;

            var data = savedatascript.s;
            var menu = DataFromMenuScript.s;
            Log("seed sources: menu=" + (menu != null ? menu.seed : 999) +
                " save=" + (data != null && data.data != null ? data.data.properties.seed : 999));
            LogCounters("before the seed test");
            Log("state before:\n" + StateText());

            // the two broken cases both look like this: the save has no seed yet, the menu does
            data.data.properties.seed = 0;
            menu.seed = 424242;
            After(0.8f, delegate
            {
                Log("with only the menu seed: " + Counters());
            });
            After(3.0f, delegate
            {
                // past the two-second write debounce, so the new world's file must exist now
                Log("state written with only the menu seed:\n" + StateText());
            });
            After(3.2f, delegate
            {
                menu.seed = -463583503;
                data.data.properties.seed = -463583503;
            });
            After(4.4f, delegate
            {
                Log("restored: " + Counters());
                Log("state restored:\n" + StateText());
                Log("done seed");
                Application.Quit();
            });
        }

        // ================================================================ run 5: daylight shots for the README

        private void BeginHero()
        {
            LoadTest();
            _stage = 0;
            _at = _t;
        }

        private void HeroStages()
        {
            if (_stage != 0) return;
            if (!WorldUp() || _t - _at < 6f) return;
            _stage = 1;

            try
            {
                var cycle = FindObjectOfType<napszakvaltakozas>();
                if (cycle != null)
                {
                    float len = cycle.dt + cycle.nt;
                    cycle.startTime = cycle.time + cycle.tekeres - len * 0.42f;
                    Log("daylight set: t should be " + (len * 0.42f));
                }
            }
            catch (Exception e) { Log("daylight failed: " + e.Message); }

            SetConfig("Enabled", true);
            SetConfig("ColorHex", "#FFFFFF");
            SetConfig("FontSize", 26f);
            SetConfig("Margin", 24f);
            SetConfig("Outline", true);
            SetConfig("Position", Pos("TopLeft"));
            SetConfig("ShowMunkas", true);

            float d = 1.6f;
            var names = new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight", "TopCenter", "BottomCenter" };
            var labels = new[] { "top-left", "top-right", "bottom-left", "bottom-right", "top-centre", "bottom-centre" };
            for (int i = 0; i < names.Length; i++)
            {
                string label = labels[i];
                object value = Pos(names[i]);
                d += 0.7f; After(d, delegate { SetConfig("Position", value); });
                d += 0.6f; After(d, delegate { Log("hero " + label + ": " + HudState()); Shot("50-hero-" + label); });
            }
            d += 0.6f; After(d, delegate { SetConfig("Position", Pos("BottomRight")); SetConfig("FontSize", 52f); SetConfig("ColorHex", "#FFDD44"); });
            d += 0.8f; After(d, delegate { Shot("51-hero-large-yellow"); SetConfig("FontSize", 26f); SetConfig("ColorHex", "#FFFFFF"); });
            d += 0.8f; After(d, delegate { Log("done hero"); Application.Quit(); });
        }

        private void CardsStages() { }

        private bool HasResetButton()
        {
            var buttons = Resources.FindObjectsOfTypeAll<Button>();
            for (int i = 0; i < buttons.Length; i++)
                if (buttons[i] != null && buttons[i].name == "ButtonResetCounters" && buttons[i].gameObject.activeInHierarchy) return true;
            return false;
        }

        private void OpenOtherCard(string id)
        {
            try
            {
                var screen = ScreenType();
                var browser = Assembly.Load("TLDRevamp").GetType("TLDRevamp.Net.ModBrowser", true);
                var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                var items = (System.Collections.IEnumerable)browser.GetMethod("Items", flags).Invoke(null, null);
                object target = null;
                foreach (var item in items)
                    if ((string)item.GetType().GetField("Id").GetValue(item) == id) target = item;
                if (target == null) { Log("other mod not in the list: " + id); return; }
                screen.GetMethod("OpenModSettings", flags).Invoke(null, new object[] { target });
                Log("opened the settings of " + id);
            }
            catch (Exception e) { Log("open other card failed: " + e.Message); }
        }

        private string PositionConfig()
        {
            return "Position=" + GetConfig("Position") + " AnchorX=" + GetConfig("AnchorX") + " AnchorY=" + GetConfig("AnchorY");
        }

        private bool AnchorsHidden()
        {
            try
            {
                var screen = ScreenType();
                var rowsField = screen.GetField("_modSettingsRows", BindingFlags.Static | BindingFlags.NonPublic);
                var rows = rowsField != null ? rowsField.GetValue(null) as RectTransform : null;
                if (rows == null) return false;
                var a = rows.Find("Setting AnchorX");
                var b = rows.Find("Setting AnchorY");
                return (a == null || !a.gameObject.activeSelf) && (b == null || !b.gameObject.activeSelf);
            }
            catch { return false; }
        }

        /// <summary>Drives the preview box the way a mouse drag does: a real screen point inside it.</summary>
        private void DragPreview(float nx, float nyTop)
        {
            try
            {
                var type = _mod.GetType("InfoDisplay.SettingsUi+FreePositionBox", true);
                Component found = null;
                var objs = Resources.FindObjectsOfTypeAll(type);
                for (int i = 0; i < objs.Length; i++)
                {
                    var c = objs[i] as Component;
                    if (c != null && c.gameObject.activeInHierarchy) { found = c; break; }
                }
                if (found == null) { Log("preview box not found"); return; }
                var box = found.GetType().GetField("Box", BindingFlags.Instance | BindingFlags.Public).GetValue(found) as RectTransform;
                if (box == null) { Log("preview box rect missing"); return; }
                var corners = new Vector3[4];
                box.GetWorldCorners(corners);
                Vector2 bl = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                Vector2 tr = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
                Vector2 point = new Vector2(bl.x + (tr.x - bl.x) * nx, bl.y + (tr.y - bl.y) * (1f - nyTop));
                var apply = found.GetType().GetMethod("ApplyAt", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                apply.Invoke(found, new object[] { point });
                Log("dragged preview to screen " + point + " (" + nx + ", " + nyTop + " from the top)");
            }
            catch (Exception e) { Log("drag preview failed: " + (e.InnerException != null ? e.InnerException.Message : e.Message)); }
        }

        /// <summary>True when the little plate's four corners are inside the preview screen.</summary>
        private string ChipInsidePreview()
        {
            try
            {
                var type = _mod.GetType("InfoDisplay.SettingsUi+FreePositionBox", true);
                Component found = null;
                var objs = Resources.FindObjectsOfTypeAll(type);
                for (int i = 0; i < objs.Length; i++)
                {
                    var c = objs[i] as Component;
                    if (c != null && c.gameObject.activeInHierarchy) { found = c; break; }
                }
                if (found == null) return "no box";
                var box = found.GetType().GetField("Box", BindingFlags.Instance | BindingFlags.Public).GetValue(found) as RectTransform;
                var chip = found.GetType().GetField("Chip", BindingFlags.Instance | BindingFlags.Public).GetValue(found) as RectTransform;
                if (box == null || chip == null) return "no rects";
                var bc = new Vector3[4]; box.GetWorldCorners(bc);
                var cc = new Vector3[4]; chip.GetWorldCorners(cc);
                float minX = bc[0].x, maxX = bc[2].x, minY = bc[0].y, maxY = bc[2].y;
                bool inside = true;
                for (int i = 0; i < 4; i++)
                    inside &= cc[i].x >= minX - 1f && cc[i].x <= maxX + 1f && cc[i].y >= minY - 1f && cc[i].y <= maxY + 1f;
                return inside + " chip=[" + cc[0] + " .. " + cc[2] + "] box=[" + bc[0] + " .. " + bc[2] + "]";
            }
            catch (Exception e) { return "chip check failed " + e.Message; }
        }

        /// <summary>True when the overlay's block is fully on screen.</summary>
        private string HudInsideScreen()
        {
            try
            {
                var canvas = HudCanvas();
                if (canvas == null) return "no canvas";
                var text = HudText();
                if (text == null) return "no text";
                var root = text.transform.parent as RectTransform;
                var c = new Vector3[4];
                root.GetWorldCorners(c);
                float minX = c[0].x, maxX = c[2].x, minY = c[0].y, maxY = c[2].y;
                bool inside = minX >= -1f && minY >= -1f && maxX <= Screen.width + 1f && maxY <= Screen.height + 1f;
                return inside + " rect=[" + minX.ToString("0") + "," + minY.ToString("0") + " .. " +
                    maxX.ToString("0") + "," + maxY.ToString("0") + "] screen=" + Screen.width + "x" + Screen.height;
            }
            catch (Exception e) { return "hud check failed " + e.Message; }
        }

        private void DumpCardColours()        {
            try
            {
                var images = Resources.FindObjectsOfTypeAll<Image>();
                for (int i = 0; i < images.Length; i++)
                {
                    var img = images[i];
                    if (img == null || img.name != "Fill" || !Chain(img.transform).Contains("InfoColourSwatch")) continue;
                    var rt = (RectTransform)img.transform;
                    var screen = RectTransformUtility.WorldToScreenPoint(null, rt.position);
                    Log("swatch: colour=" + img.color + " screen=" + screen + " rect=" + rt.rect);
                }
                var texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
                for (int i = 0; i < texts.Length; i++)
                {
                    var tx = texts[i];
                    if (tx == null) continue;
                    if (tx.name == "InfoColourHex") Log("hex label: " + tx.text);
                }
                var sliders = Resources.FindObjectsOfTypeAll<Slider>();
                for (int i = 0; i < sliders.Length; i++)
                {
                    var s = sliders[i];
                    if (s == null || !s.gameObject.activeInHierarchy) continue;
                    if (s.name != "Color0" && s.name != "Color1" && s.name != "Color2") continue;
                    var rt = (RectTransform)s.transform;
                    Log("slider " + s.name + " value=" + s.value + " screen=" + RectTransformUtility.WorldToScreenPoint(null, rt.position) + " rect=" + rt.rect);
                }
            }
            catch (Exception e) { Log("card colours failed: " + e.Message); }
        }

        private void ScrollCard(float position)
        {
            try
            {
                var screen = ScreenType();
                var field = screen.GetField("_modSettingsScroll", BindingFlags.Static | BindingFlags.NonPublic);
                var scroll = field != null ? field.GetValue(null) as ScrollRect : null;
                if (scroll == null) { Log("no settings scroll"); return; }
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = position;
                Log("card scrolled to " + position);
            }
            catch (Exception e) { Log("scroll failed: " + e.Message); }
        }

        private void OpenModsList()
        {
            try
            {
                var screen = ScreenType();
                screen.GetMethod("Open", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { null, false });
                Log("mods list opened");
            }
            catch (Exception e) { Log("mods list failed: " + e.Message); }
        }

        private string CardState()
        {
            try
            {
                var screen = ScreenType();
                var visible = screen.GetProperty("IsVisible", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                bool shown = visible != null && (bool)visible.GetValue(null, null);
                var canvas = GameObject.Find("UIOVERLAY");
                return "IsVisible=" + shown + " canvases=" + (canvas == null ? "none" : canvas.activeInHierarchy.ToString());
            }
            catch (Exception e) { return "card state failed " + e.Message; }
        }

        private void BeginShots()
        {
            LoadTest();
            _stage = 0;
            _at = _t;
        }

        private void ShotsStages()
        {
            if (_stage != 0) return;
            if (!WorldUp() || _t - _at < 6f) return;
            _stage = 1;

            SetConfig("Enabled", true);
            SetConfig("ColorHex", "#FF00FF");
            SetConfig("FontSize", 36f);
            SetConfig("Margin", 30f);
            SetConfig("Outline", true);

            float d = 0.5f;
            var names = new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight", "TopCenter", "BottomCenter" };
            var labels = new[] { "top-left", "top-right", "bottom-left", "bottom-right", "top-centre", "bottom-centre" };
            for (int i = 0; i < names.Length; i++)
            {
                string label = labels[i];
                object value = Pos(names[i]);
                d += 0.6f; After(d, delegate { SetConfig("Position", value); });
                d += 0.7f; After(d, delegate { Log("shot " + label + ": " + HudState()); Shot("30-pos-" + label); });
            }

            d += 0.6f; After(d, delegate { SetConfig("ColorHex", "#FFFFFF"); SetConfig("FontSize", 22f); SetConfig("Position", Pos("TopLeft")); });
            d += 0.7f; After(d, delegate { Shot("31-white-22-outline"); });
            d += 0.5f; After(d, delegate { SetConfig("Outline", false); });
            d += 0.6f; After(d, delegate { Shot("32-white-22-no-outline"); });
            d += 0.5f; After(d, delegate { SetConfig("FontSize", 60f); SetConfig("Outline", true); SetConfig("Position", Pos("BottomRight")); });
            d += 0.7f; After(d, delegate { Shot("33-white-60"); });

            d += 0.5f; After(d, delegate { OpenSettingsCard(); });
            d += 1.2f; After(d, delegate { Shot("34-card"); });
            d += 1f; After(d, delegate { Log("done shots"); Application.Quit(); });
        }

        private string OutlineState()
        {
            try
            {
                var canvas = HudCanvas();
                if (canvas == null) return "no canvas";
                var texts = canvas.GetComponentsInChildren<TextMeshProUGUI>(true);
                int active = 0, total = 0;
                for (int i = 0; i < texts.Length; i++)
                {
                    if (texts[i] == null || !texts[i].name.StartsWith("Outline")) continue;
                    total++;
                    if (texts[i].gameObject.activeSelf) active++;
                }
                return "outline labels " + active + "/" + total;
            }
            catch (Exception e) { return "outline state failed " + e.Message; }
        }

        private void PauseMenu()
        {
            try
            {
                Log("pause menu: PressedEscape");
                mainscript.s.PressedEscape(false, false);
            }
            catch (Exception e) { Log("pause menu call failed: " + e); }
        }

        private void SetDriven(float km)
        {
            try
            {
                var data = savedatascript.s;
                if (data == null || data.data == null) { Log("no save data"); return; }
                data.data.properties.driven = km;
                Log("driven set to " + km);
            }
            catch (Exception e) { Log("driven failed: " + e.Message); }
        }

        private void WhenWorldUp(float after, Action action)
        {
            _whenWorldReady = action;
            _whenWorldAfter = _t + after;
        }

        private void DeathTest()
        {
            try
            {
                Log("before the death test: " + Counters());
                var hooks = _mod.GetType("InfoDisplay.Hooks", true);
                var method = hooks.GetMethod("OnPlayerDeath", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                method.Invoke(null, new object[] { mainscript.s.player });
                Log("after calling the death prefix: " + Counters());
                Log("state file:\n" + StateText());
            }
            catch (Exception e) { Log("death test failed: " + e.InnerException + " / " + e.Message); }
        }

        private void ResetTest()
        {
            try
            {
                OpenSettingsCard();
                Button reset = null;
                var buttons = Resources.FindObjectsOfTypeAll<Button>();
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null && buttons[i].name == "ButtonResetCounters") { reset = buttons[i]; break; }
                }
                if (reset == null) { Log("reset button not found"); return; }
                var rt = (RectTransform)reset.transform;
                Log("reset button at " + rt.anchoredPosition + " size " + rt.rect + " parent " + rt.parent.name);
                reset.onClick.Invoke();
                Log("reset pressed: " + Counters());
            }
            catch (Exception e) { Log("reset test failed: " + e.InnerException + " / " + e.Message); }
        }

        // ================================================================ the settings card

        private static Type ScreenType()
        {
            var asm = Assembly.Load("TLDRevamp");
            return asm == null ? null : asm.GetType("TLDRevamp.Net.ModsScreen", false);
        }

        private void OpenSettingsCard()
        {
            try
            {
                var screen = ScreenType();
                var browser = Assembly.Load("TLDRevamp").GetType("TLDRevamp.Net.ModBrowser", true);
                var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                screen.GetMethod("Open", flags).Invoke(null, new object[] { null, false });

                var items = (System.Collections.IEnumerable)browser.GetMethod("Items", flags).Invoke(null, null);
                object target = null;
                foreach (var item in items)
                {
                    var id = (string)item.GetType().GetField("Id").GetValue(item);
                    if (id == ModId) target = item;
                }
                if (target == null) { Log("mod not in the list"); return; }
                screen.GetMethod("OpenModSettings", flags).Invoke(null, new object[] { target });
                Log("card open:\n" + SettingsView(null));
                DumpControls();
            }
            catch (Exception e) { Log("open settings failed: " + e); }
        }

        private string SettingsView(string press)
        {
            try
            {
                var screen = ScreenType();
                if (screen == null) return "(no ModsScreen)";
                var m = screen.GetMethod("SettingsView", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                return (string)m.Invoke(null, new object[] { press });
            }
            catch (Exception e) { return "SettingsView failed: " + e.Message; }
        }

        private void PressButton(string rowKey, string label)
        {
            Log("press " + rowKey + " / " + label + " -> " + SettingsView(rowKey + ":" + label));
        }

        private void CloseSettings()
        {
            try
            {
                var screen = ScreenType();
                if (screen == null) return;
                var closeSettings = screen.GetMethod("CloseModSettings", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (closeSettings != null) closeSettings.Invoke(null, null);
                var close = screen.GetMethod("Close", BindingFlags.Static | BindingFlags.Public);
                if (close != null) close.Invoke(null, null);
                Log("settings closed");
            }
            catch (Exception e) { Log("close settings failed: " + e.Message); }
        }

        private void DumpControls()
        {
            var buttons = Resources.FindObjectsOfTypeAll<Button>();
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = buttons[i];
                if (b == null || !b.gameObject.activeInHierarchy) continue;
                var chain = Chain(b.transform);
                if (!chain.Contains("Setting Position") && b.name != "ButtonResetCounters") continue;
                var rt = (RectTransform)b.transform;
                var label = b.GetComponentInChildren<TextMeshProUGUI>(true);
                Log("button " + b.name + " [" + (label == null ? "?" : label.text) + "] rect=" + rt.rect +
                    " pos=" + rt.anchoredPosition + " chain=" + chain);
            }
            var sliders = Resources.FindObjectsOfTypeAll<Slider>();
            int found = 0;
            for (int i = 0; i < sliders.Length; i++)
            {
                var s = sliders[i];
                if (s == null || !s.gameObject.activeInHierarchy) continue;
                if (s.name != "Slider" && !s.name.StartsWith("Color")) continue;
                found++;
                var rt = (RectTransform)s.transform;
                Log("slider " + s.name + " value=" + s.value + " min=" + s.minValue + " max=" + s.maxValue +
                    " rect=" + rt.rect + " pos=" + rt.anchoredPosition + " row=" + Chain(s.transform));
            }
            Log("sliders found: " + found);
            var images = Resources.FindObjectsOfTypeAll<Image>();
            for (int i = 0; i < images.Length; i++)
            {
                var img = images[i];
                if (img == null || img.name != "Fill" || !Chain(img.transform).Contains("InfoColourSwatch")) continue;
                Log("swatch colour " + img.color + " rect=" + ((RectTransform)img.transform.parent).rect);
            }
            var texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            for (int i = 0; i < texts.Length; i++)
            {
                var tx = texts[i];
                if (tx == null || !tx.gameObject.activeInHierarchy) continue;
                if (tx.name == "InfoColourHex") Log("hex label: " + tx.text);
            }
        }

        private void DragSliders()
        {
            try
            {
                SetSlider("Color0", 255f);
                SetSlider("Color1", 60f);
                SetSlider("Color2", 20f);
                SetSlider("Slider", 40f);
                Log("after sliders: Color=" + GetConfig("ColorHex") + " FontSize=" + GetConfig("FontSize") +
                    " Margin=" + GetConfig("Margin"));
            }
            catch (Exception e) { Log("slider drag failed: " + e.Message); }
        }

        private void SetSlider(string name, float value)
        {
            var sliders = Resources.FindObjectsOfTypeAll<Slider>();
            for (int i = 0; i < sliders.Length; i++)
            {
                var s = sliders[i];
                if (s == null || !s.gameObject.activeInHierarchy || s.name != name) continue;
                s.value = value;
                Log("moved slider " + name + " to " + value + " (now " + s.value + ")");
                return;
            }
            Log("slider not found: " + name);
        }

        // ================================================================ world and kills

        private void LoadTest()
        {
            try
            {
                Log("loading TEST");
                menuhandler.s.saveScreen.Load(pathscript.SaveDataName("TEST"));
            }
            catch (Exception e) { Log("load failed: " + e); }
        }

        private static bool WorldUp()
        {
            var g = mainscript.s;
            return g != null && g.player != null;
        }

        private string WorldLine()
        {
            try
            {
                var data = savedatascript.s;
                return "player=" + (mainscript.s.player != null) +
                    " seed=" + (data != null && data.data != null ? data.data.properties.seed : -1) +
                    " driven=" + (data != null && data.data != null ? data.data.properties.driven : -1f) +
                    " cursor=" + Cursor.lockState + "/" + Cursor.visible;
            }
            catch (Exception e) { return "world log failed " + e.Message; }
        }

        private string CycleLine()
        {
            var cycle = FindObjectOfType<napszakvaltakozas>();
            return cycle == null ? "none" : "t=" + cycle.t + " len=" + (cycle.dt + cycle.nt);
        }

        private string CreaturesLine()
        {
            var rabbits = FindObjectsOfType<nyulscript>();
            var munkas = FindObjectsOfType<newAiScript>();
            var sb = new StringBuilder();
            sb.Append("rabbits=").Append(rabbits.Length).Append(" munkas=").Append(munkas.Length);
            for (int i = 0; i < rabbits.Length && i < 2; i++)
                sb.Append(" [rabbit breakable=").Append(rabbits[i].breakable != null).Append("]");
            return sb.ToString();
        }

        private void KillTest()
        {
            try
            {
                LogCounters("before the kill test");
                var rabbits = FindObjectsOfType<nyulscript>();
                if (rabbits.Length == 0) Log("no rabbit to kill");
                else
                {
                    var brk = rabbits[0].breakable;
                    Log("rabbit breakable=" + (brk != null) + " AI.nyul=" + (brk != null && brk.AI != null && brk.AI.nyul != null));
                    if (brk != null)
                    {
                        brk.Break();
                        LogCounters("after one Break");
                        brk.Break();
                        LogCounters("after a second Break on the same rabbit");
                    }
                }
                if (FindObjectsOfType<newAiScript>().Length == 0) { Log("no munkas in the world; spawning the prefab"); SpawnMunkas(); }
                else
                {
                    var m = FindObjectsOfType<newAiScript>()[0];
                    if (m.breakable != null) { m.breakable.Break(); LogCounters("after breaking a munkas"); }
                }
            }
            catch (Exception e) { Log("kill test failed: " + e); }
        }

        private void SpawnMunkas()
        {
            try
            {
                var dbType = typeof(itemdatabase);
                var db = dbType.GetField("s", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
                if (db == null) { Log("itemdatabase.s is null"); return; }
                var prefab = dbType.GetField("gmunkas01", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(db) as GameObject;
                if (prefab == null) { Log("gmunkas01 prefab missing"); return; }
                var spawned = Instantiate(prefab);
                spawned.transform.position = mainscript.s.player.transform.position + mainscript.s.player.transform.forward * 2f;
                var brk = spawned.GetComponentInChildren<breakablescript>(true);
                Log("spawned munkas: breakable=" + (brk != null) + " newAI=" + (brk != null && brk.newAI != null));
                if (brk != null) { brk.Break(); LogCounters("after breaking the spawned munkas"); }
            }
            catch (Exception e) { Log("munkas spawn failed: " + e.Message); }
        }

        private void DayTest()
        {
            try
            {
                var cycle = FindObjectOfType<napszakvaltakozas>();
                if (cycle == null) { Log("no day cycle"); return; }
                float length = cycle.dt + cycle.nt;
                LogCounters("before the day roll");
                Log("cycle before: t=" + cycle.t + " startTime=" + cycle.startTime + " time=" + cycle.time + " len=" + length);
                cycle.startTime = cycle.time + cycle.tekeres - (length - 1.5f);
                After(3f, delegate { LogCounters("after the day roll"); });
            }
            catch (Exception e) { Log("day test failed: " + e); }
        }

        // ================================================================ measuring

        private void BeginMeasure(string label)
        {
            _measLabel = label;
            _measFrames = 0;
            _measMs = 0;
            _measMemStart = GC.GetTotalMemory(false);
            _measCollections = GC.CollectionCount(0);
            _measuring = true;
            Log("measure start: " + label);
        }

        private void EndMeasure()
        {
            _measuring = false;
            long memEnd = GC.GetTotalMemory(false);
            Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "measure end: {0}: frames={1} avg={2:0.00} ms ({3:0.0} fps) gen0={4} managed delta={5:0.0} KB",
                _measLabel, _measFrames, _measMs / Math.Max(1, _measFrames), 1000.0 * _measFrames / Math.Max(0.001, _measMs),
                GC.CollectionCount(0) - _measCollections, (memEnd - _measMemStart) / 1024.0));
        }

        // ================================================================ state, hud, misc

        private string MenuState()
        {
            try
            {
                var menu = menuhandler.s;
                if (menu == null) return "cursor=" + Cursor.lockState + "/" + Cursor.visible + " menu none";
                return "cursor=" + Cursor.lockState + "/" + Cursor.visible +
                    " menu=" + Active(menu.Menu) + "/" + Active(menu.SaveLoadObject) + "/" + Active(menu.SettingsObject) + "/" + Active(menu.GInventory) +
                    " world=" + WorldUp();
            }
            catch (Exception e) { return "menu state failed " + e.Message; }
        }

        private static string Active(GameObject go)
        {
            try { return go != null && go.activeInHierarchy ? "on" : "off"; }
            catch { return "?"; }
        }

        private static Canvas HudCanvas()
        {
            var canvases = Resources.FindObjectsOfTypeAll<Canvas>();
            for (int i = 0; i < canvases.Length; i++)
                if (canvases[i] != null && canvases[i].name == "InfoDisplayCanvas") return canvases[i];
            return null;
        }

        private static TextMeshProUGUI HudText()
        {
            var canvas = HudCanvas();
            if (canvas == null) return null;
            var texts = canvas.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++) if (texts[i] != null && texts[i].name == "Text") return texts[i];
            return null;
        }

        private string HudState()
        {
            try
            {
                var canvas = HudCanvas();
                if (canvas == null) return "no canvas";
                var text = HudText();
                if (text == null) return "canvas " + (canvas.enabled ? "on" : "off") + " no text";
                var root = (RectTransform)text.transform.parent;
                return "canvas " + (canvas.enabled ? "on" : "off") + " text=[" + text.text.Replace("\n", " | ") + "]" +
                    " size=" + text.fontSize + " colour=" + text.color + " anchor=" + root.anchorMin + " pos=" + root.anchoredPosition;
            }
            catch (Exception e) { return "hud error " + e.Message; }
        }

        private void CheckHudObjects()
        {
            int canvases = 0, huds = 0;
            var all = Resources.FindObjectsOfTypeAll<Canvas>();
            for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].name == "InfoDisplayCanvas") canvases++;
            var objs = Resources.FindObjectsOfTypeAll(_mod.GetType("InfoDisplay.Hud"));
            for (int i = 0; i < objs.Length; i++) if (objs[i] != null) huds++;
            Log("hud objects: canvases=" + canvases + " hud components=" + huds);
        }

        private void CheckPatches()
        {
            try
            {
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var death = Harmony.GetPatchInfo(typeof(fpscontroller).GetMethod("Death2", flags));
                var brk = Harmony.GetPatchInfo(typeof(breakablescript).GetMethod("Break", flags));
                Log("patches: Death2 owners=" + Owners(death) + " Break owners=" + Owners(brk));
            }
            catch (Exception e) { Log("patch check failed: " + e.Message); }
        }

        private static string Owners(HarmonyLib.Patches info)
        {
            if (info == null) return "none";
            var list = new List<string>(info.Owners);
            return list.Count == 0 ? "none" : string.Join(", ", list.ToArray());
        }

        private object Pos(string name)
        {
            var type = _plugin.GetNestedType("HudPosition", BindingFlags.Public | BindingFlags.NonPublic);
            return Enum.Parse(type, name);
        }

        private object Entry(string name)
        {
            return _plugin.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
        }

        private string GetConfig(string name)
        {
            var entry = Entry(name);
            return Convert.ToString(entry.GetType().GetProperty("Value").GetValue(entry, null), System.Globalization.CultureInfo.InvariantCulture);
        }

        private void SetConfig(string name, object value)
        {
            try
            {
                var entry = Entry(name);
                entry.GetType().GetProperty("BoxedValue").SetValue(entry, value, null);
            }
            catch (Exception e) { Log("set " + name + " failed: " + (e.InnerException != null ? e.InnerException.Message : e.Message)); }
        }

        private long Counter(string name)
        {
            return Convert.ToInt64(Entry(name), System.Globalization.CultureInfo.InvariantCulture);
        }

        private string Counters()
        {
            return "day=" + Counter("Day") + " deaths=" + Counter("Deaths") + " munkas=" + Counter("MunkasKilled") +
                " rabbits=" + Counter("RabbitsKilled");
        }

        private void LogCounters(string where)
        {
            Log(where + ": " + Counters());
        }

        private string StateText()
        {
            try
            {
                var dir = Path.Combine(Path.Combine(Paths.BepInExRootPath, "config"), "InfoDisplay");
                if (!Directory.Exists(dir)) return "(no state dir)";
                var sb = new StringBuilder();
                foreach (var file in Directory.GetFiles(dir, "*.txt"))
                    sb.Append(Path.GetFileName(file)).Append(":\n").Append(File.ReadAllText(file).Trim()).Append('\n');
                return sb.Length == 0 ? "(no state file)" : sb.ToString();
            }
            catch (Exception e) { return "state read failed " + e.Message; }
        }

        private void LogStateFile()
        {
            Log("state file:\n" + StateText());
        }

        private void After(float delay, Action action)
        {
            _queue.Add(new object[] { _t + delay, action });
        }

        private void Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_shotDir, name + ".png"));
            Log("shot " + name);
        }

        private void Next(int stage)
        {
            _stage = stage;
            _at = _t;
        }

        private static string Chain(Transform t)
        {
            var names = new List<string>();
            int guard = 0;
            while (t != null && guard++ < 6) { names.Add(t.name); t = t.parent; }
            return string.Join("/", names.ToArray());
        }

        private static void Log(string s)
        {
            Debug.Log("[InfoDisplayTest] " + s);
            try { File.AppendAllText(Path.Combine(Paths.BepInExRootPath, "InfoDisplayTest.txt"), s + "\n"); } catch { }
        }
    }
}
