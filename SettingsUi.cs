using System;
using System.Globalization;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace InfoDisplay
{
    /// <summary>
    /// RevaMP draws a mod's BepInEx config as a row per entry: an on/off button, a button that cycles
    /// an enum, a -/+ stepper for a ranged number, a typed field for the rest. That is usable but not
    /// what an overlay wants: six positions are five clicks away, a font size moves in steps of four
    /// pixels and there is no colour picker at all.
    ///
    /// This class patches the private static Control(RectTransform, ConfigEntryBase, float) method of
    /// TLDRevamp.Net.ModsScreen and, for this mod's four entries only, replaces the control:
    ///
    ///   Position   six buttons, one per preset, the chosen one in RevaMP's green
    ///   Color      three 0-255 sliders (R, G, B) writing the #RRGGBB text entry
    ///   FontSize   a slider, 8-96 px
    ///   Margin     a slider, 0-160 px
    ///
    /// Two more things are added to the card: a colour swatch with its hex in the TEXT section header,
    /// and a "Reset counters" button at the card's top right.
    ///
    /// Everything is looked up by reflection and bound by parameter position, and the rows are
    /// recognised by the ConfigEntry object itself rather than by their labels, so the mod does not
    /// need TLDRevamp at load time; without RevaMP (or if a future RevaMP renames those methods) the
    /// card keeps its normal controls and the overlay keeps working from the config file.
    /// </summary>
    internal static class SettingsUi
    {
        private static bool _installed;
        private static bool _tried;
        private static bool _controlPatched;
        private static bool _warned;
        private static Type _screen;
        private static FieldInfo _modSettingsField;
        private static FieldInfo _rowsField;
        private static Button _buttonTemplate;
        private static TextMeshProUGUI _paperStyle;

        private static readonly Color ButtonGrey = new Color32(0x82, 0x82, 0x82, 0xFF);
        private static readonly Color ButtonGreen = new Color32(0x4F, 0xB8, 0x1E, 0xFF);
        private static readonly Color ButtonOrange = new Color32(0xFF, 0x64, 0x00, 0xFF);
        private static readonly Color Ink = new Color32(0x28, 0x28, 0x28, 0xFF);
        private static readonly Color Faded = new Color32(0x6E, 0x66, 0x50, 0xFF);

        internal static void Install()
        {
            if (_installed || _tried) return;
            _tried = true;
            if (TryInstall()) return;
            // TLDRevamp may load after this plugin: patch as soon as its assembly appears.
            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
        }

        private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs e)
        {
            if (_installed) return;
            if (!TryInstall()) return;
            AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
        }

        private static bool TryInstall()
        {
            try
            {
                Type screen = null;
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length && screen == null; i++)
                {
                    screen = assemblies[i].GetType("TLDRevamp.Net.ModsScreen", false);
                }
                if (screen == null) return false;

                _screen = screen;
                _modSettingsField = screen.GetField("_modSettings", BindingFlags.Static | BindingFlags.NonPublic);
                _rowsField = screen.GetField("_modSettingsRows", BindingFlags.Static | BindingFlags.NonPublic);

                if (!_controlPatched)
                {
                    var control = FindMethod(screen, "Control", 3, "RectTransform\tConfigEntryBase\tSingle");
                    if (control == null)
                    {
                        if (!_warned)
                        {
                            _warned = true;
                            Plugin.Log.LogWarning("RevaMP ModsScreen.Control not found; the settings card keeps its normal controls");
                        }
                        return false;
                    }
                    var harmony = new Harmony(Plugin.Guid + ".ui");
                    harmony.Patch(control, prefix: new HarmonyMethod(FindPatch(typeof(SettingsUi), "ControlPrefix")));
                    _controlPatched = true;
                }

                var openMethod = FindMethod(screen, "OpenModSettings", 1, null);
                if (openMethod != null)
                {
                    try
                    {
                        var harmony = new Harmony(Plugin.Guid + ".ui.card");
                        harmony.Patch(openMethod, postfix: new HarmonyMethod(FindPatch(typeof(SettingsUi), "CardPostfix")));
                    }
                    catch (Exception e)
                    {
                        Plugin.Log.LogWarning("card extras failed (" + e.Message + "); the controls still work");
                    }
                }

                _installed = true;
                Plugin.Log.LogInfo("position buttons, colour/size sliders and the counter reset installed into the RevaMP settings card");
                return true;
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    Plugin.Log.LogWarning("settings card unavailable (" + e.GetType().Name + ": " + e.Message + ")");
                }
                return false;
            }
        }

        private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static MethodInfo FindMethod(Type type, string name, int parameters, string signature)
        {
            var all = type.GetMethods(AnyStatic);
            for (int i = 0; i < all.Length; i++)
            {
                var m = all[i];
                if (m.Name != name || m.GetParameters().Length != parameters) continue;
                if (signature == null) return m;
                var names = new System.Text.StringBuilder();
                var ps = m.GetParameters();
                for (int p = 0; p < ps.Length; p++)
                {
                    if (p > 0) names.Append('\t');
                    names.Append(ps[p].ParameterType.Name);
                }
                if (names.ToString() == signature) return m;
            }
            return null;
        }

        private static MethodInfo FindPatch(Type type, string name)
        {
            var all = type.GetMethods(AnyStatic);
            for (int i = 0; i < all.Length; i++) if (all[i].Name == name) return all[i];
            return null;
        }

        private static readonly string[] IdFields = { "Id", "id", "ID" };

        private static string EntryId(object entry)
        {
            if (entry == null) return null;
            var type = entry.GetType();
            for (int i = 0; i < IdFields.Length; i++)
            {
                var field = type.GetField(IdFields[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null && field.FieldType == typeof(string)) return (string)field.GetValue(entry);
                var property = type.GetProperty(IdFields[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (property != null && property.PropertyType == typeof(string)) return (string)property.GetValue(entry, null);
            }
            return null;
        }

        /// <summary>
        /// Runs instead of ModsScreen.Control for this mod's four entries; true lets the original run.
        /// The arguments arrive as objects (the attribute lists only tell Harmony their count, not
        /// their types), so they are cast here.
        /// </summary>
        private static bool ControlPrefix(object __0, object __1, object __2)
        {
            var row = __0 as RectTransform;
            var entry = __1 as ConfigEntryBase;
            if (row == null || entry == null) return true;
            float width = __2 is float ? (float)__2 : 420f;

            try
            {
                if (ReferenceEquals(entry, Plugin.Position))
                {
                    BuildPositions(row, entry, width);
                    return false;
                }
                if (ReferenceEquals(entry, Plugin.AnchorX) || ReferenceEquals(entry, Plugin.AnchorY))
                {
                    // written by the drag box inside the Position row; two -/+ steppers would only
                    // be noise in the card (the values are still in the cfg for anyone who wants them)
                    row.gameObject.SetActive(false);
                    return false;
                }
                if (ReferenceEquals(entry, Plugin.ColorHex))
                {
                    BuildColor(row, entry as ConfigEntry<string>, width);
                    return false;
                }
                if (ReferenceEquals(entry, Plugin.FontSize) || ReferenceEquals(entry, Plugin.Margin))
                {
                    BuildNumber(row, entry as ConfigEntry<float>, width);
                    return false;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("settings row for " + entry.Definition.Key + " failed (" + e.GetType().Name + ": " + e.Message + "); using the normal control");
                return true;
            }
            return true;
        }

        // ---------------------------------------------------------------- the four controls

        private static void BuildPositions(RectTransform row, ConfigEntryBase entry, float width)
        {
            CacheCardLook();
            GrowRow(row, 344f);

            var caption = NewText(row, "PresetsCaption", 16f, 0f, width, 16f);
            caption.fontSize = 14f;
            caption.color = Faded;
            caption.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            caption.alignment = TextAlignmentOptions.MidlineLeft;
            caption.text = "Presets";

            var labels = new[] { "Top left", "Top right", "Bottom left", "Bottom right", "Top centre", "Bottom centre" };
            var values = new[]
            {
                Plugin.HudPosition.TopLeft, Plugin.HudPosition.TopRight, Plugin.HudPosition.BottomLeft,
                Plugin.HudPosition.BottomRight, Plugin.HudPosition.TopCenter, Plugin.HudPosition.BottomCenter
            };

            var buttons = new Button[6];
            for (int i = 0; i < 6; i++)
            {
                int index = i;
                var b = MakeButton(row, labels[i]);
                if (b == null) continue;
                int col = i % 3;
                int line = i / 3;
                TopRight((RectTransform)b.transform, 16f + (2 - col) * 142f, 18f + line * 38f, 136f, 34f);
                SetLabel(b, labels[i], 22f);
                b.onClick = new Button.ButtonClickedEvent();
                b.onClick.AddListener(delegate
                {
                    entry.BoxedValue = values[index];
                    RefreshPositions(row);
                });
                buttons[i] = b;
            }

            // the free-position preview: a 16:9 screen you can drag the overlay around in
            var frameGo = new GameObject("PositionPreview", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(row, false);
            var frameRt = (RectTransform)frameGo.transform;
            TopRight(frameRt, 16f, 98f, width, 236f);
            var frame = frameGo.GetComponent<Image>();
            frame.color = Ink;
            frame.raycastTarget = false;

            var screenGo = new GameObject("PositionPreviewScreen", typeof(RectTransform), typeof(Image));
            screenGo.transform.SetParent(frameRt, false);
            var screenRt = (RectTransform)screenGo.transform;
            screenRt.anchorMin = Vector2.zero;
            screenRt.anchorMax = Vector2.one;
            screenRt.offsetMin = new Vector2(2f, 2f);
            screenRt.offsetMax = new Vector2(-2f, -2f);
            var screen = screenGo.GetComponent<Image>();
            screen.color = new Color32(0x1B, 0x1F, 0x23, 0xFF);
            screen.raycastTarget = true;

            var chipGo = new GameObject("Chip", typeof(RectTransform), typeof(Image));
            chipGo.transform.SetParent(screenRt, false);
            var chipRt = (RectTransform)chipGo.transform;
            chipRt.anchorMin = chipRt.anchorMax = new Vector2(0.02f, 0.98f);
            chipRt.pivot = new Vector2(0f, 1f);
            chipRt.sizeDelta = new Vector2(112f, 46f);
            var chip = chipGo.GetComponent<Image>();
            chip.color = new Color(0f, 0f, 0f, 0.55f);
            chip.raycastTarget = false;

            var chipText = NewText(chipRt, "ChipText", 4f, 3f, 104f, 40f);
            var chipTextRt = (RectTransform)chipText.transform;
            chipTextRt.anchorMin = Vector2.zero;
            chipTextRt.anchorMax = Vector2.one;
            chipTextRt.offsetMin = new Vector2(4f, 3f);
            chipTextRt.offsetMax = new Vector2(-4f, -3f);
            chipText.fontSize = 13f;
            chipText.alignment = TextAlignmentOptions.Center;
            chipText.color = Plugin.ColorValue;
            chipText.text = "Day 3\n128.4 km";

            var hint = NewText(screenRt, "PositionHint", 10f, 8f, 260f, 18f);
            var hintRt = (RectTransform)hint.transform;
            hintRt.anchorMin = hintRt.anchorMax = new Vector2(0f, 0f);
            hintRt.pivot = new Vector2(0f, 0f);
            hintRt.anchoredPosition = new Vector2(10f, 8f);
            hint.fontSize = 13f;
            hint.color = new Color32(0x9A, 0xA0, 0xA6, 0xFF);
            hint.alignment = TextAlignmentOptions.MidlineLeft;
            hint.text = "Drag to place the overlay";

            var box = screenGo.AddComponent<FreePositionBox>();
            box.PositionEntry = entry;
            box.AnchorX = Plugin.AnchorX;
            box.AnchorY = Plugin.AnchorY;
            box.Margin = Plugin.Margin;
            box.FontSize = Plugin.FontSize;
            box.Box = screenRt;
            box.Chip = chipRt;
            box.ChipText = chipText;
            box.Refresh();

            var picker = row.gameObject.AddComponent<PositionPicker>();
            picker.Entry = entry;
            picker.Buttons = buttons;
            picker.Values = values;
            picker.Refresh();
        }

        private static void GrowRow(RectTransform row, float height)
        {
            var layout = row.GetComponent<LayoutElement>();
            if (layout != null) layout.preferredHeight = height;
            var parent = row.parent as RectTransform;
            if (parent != null) LayoutRebuilder.MarkLayoutForRebuild(parent);
        }

        private static void RefreshPositions(RectTransform row)
        {
            var picker = row.GetComponent<PositionPicker>();
            if (picker != null) picker.Refresh();
        }

        private static void BuildColor(RectTransform row, ConfigEntry<string> entry, float width)
        {
            if (entry == null) return;
            CacheCardLook();

            const float valueWidth = 40f;
            float valueRight = 16f;
            float sliderRight = valueRight + valueWidth + 8f;
            float sliderWidth = Mathf.Max(60f, width - sliderRight);

            // The row is 150 px tall (this entry's help text is long), so the three channels get
            // 28 px sliders instead of squeezing them into RevaMP's 64 px control slot.
            const float sliderHeight = 28f;
            const float sliderStep = 30f;

            var sliders = new Slider[3];
            var values = new TMP_Text[3];
            var fills = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                float top = 8f + i * sliderStep;
                Image fill;
                RectTransform handle;
                var slider = MakeSlider(row, "Color" + i, sliderRight, top, sliderWidth, sliderHeight, 0f, 255f, true,
                    GradientSprite(i), out fill, out handle);
                slider.onValueChanged.AddListener(delegate { PushColor(row); });
                slider.gameObject.AddComponent<DragSaver>().Entry = entry;

                var value = NewText(row, "ColorValue" + i, valueRight, top, valueWidth, sliderHeight);
                value.fontSize = 19f;
                value.enableAutoSizing = true;
                value.fontSizeMax = 19f;
                value.fontSizeMin = 10f;
                value.alignment = TextAlignmentOptions.MidlineRight;
                value.color = Ink;

                sliders[i] = slider;
                values[i] = value;
                fills[i] = fill;
            }

            var owner = row.gameObject.AddComponent<ColorSliders>();
            owner.Entry = entry;
            owner.Sliders = sliders;
            owner.Values = values;
            owner.Fills = fills;
            owner.Sync();
        }

        private static void PushColor(RectTransform row)
        {
            var owner = row.GetComponent<ColorSliders>();
            if (owner != null) owner.Push();
        }

        private static void BuildNumber(RectTransform row, ConfigEntry<float> entry, float width)
        {
            if (entry == null) return;
            CacheCardLook();

            var range = entry.Description != null ? entry.Description.AcceptableValues as AcceptableValueRange<float> : null;
            float min = range != null ? range.MinValue : 0f;
            float max = range != null ? range.MaxValue : 100f;

            Image fill;
            RectTransform handle;
            var slider = MakeSlider(row, "Slider", 84f, 14f, Mathf.Max(60f, width - 84f), 64f, min, max, true, null, out fill, out handle);
            slider.onValueChanged.AddListener(delegate { PushNumber(row); });
            slider.gameObject.AddComponent<DragSaver>().Entry = entry;

            var value = NewText(row, "Value", 16f, 14f, 52f, 64f);
            value.fontSize = 32f;
            value.fontSizeMax = 32f;
            value.fontSizeMin = 14f;
            value.enableAutoSizing = true;
            value.alignment = TextAlignmentOptions.Center;
            value.color = Ink;

            var binding = row.gameObject.AddComponent<NumberSlider>();
            binding.Entry = entry;
            binding.Slider = slider;
            binding.Value = value;
            binding.Fill = fill;
            binding.Sync();
        }

        private static void PushNumber(RectTransform row)
        {
            var binding = row.GetComponent<NumberSlider>();
            if (binding != null) binding.Push();
        }

        // ---------------------------------------------------------------- card extras

        /// <summary>The colour swatch in the TEXT header and the reset button at the card's top right.</summary>
        private static void CardPostfix(object __0)
        {
            try
            {
                if (__0 is Type) return;          // Harmony's __0 fallback: no entry this time
                if (_screen == null || !_installed) return;
                CacheCardLook();

                var modSettings = _modSettingsField != null ? _modSettingsField.GetValue(null) as GameObject : null;
                // The card object is shared by every mod's settings, so our button must go when another
                // mod's settings are opened; the rows (and the swatch with them) are rebuilt anyway.
                if (modSettings != null) RemoveResetButton(modSettings.transform);

                if (EntryId(__0) != Plugin.Guid) return;

                var rows = _rowsField != null ? _rowsField.GetValue(null) as RectTransform : null;
                if (rows != null) AddSwatch(rows);
                if (modSettings != null) AddResetButton(modSettings.transform);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("card extras failed (" + e.GetType().Name + ": " + e.Message + ")");
            }
        }

        private static void RemoveResetButton(Transform modSettings)
        {
            var card = modSettings.Find("Card");
            if (card == null) return;
            var old = card.Find("ButtonResetCounters");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
        }

        private static void AddSwatch(RectTransform rows)
        {
            var section = rows.Find("Section Text");
            if (section == null) return;

            var old = section.Find("InfoColourSwatch");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);

            var frameGo = new GameObject("InfoColourSwatch", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(section, false);
            var frameRt = (RectTransform)frameGo.transform;
            TopRight(frameRt, 16f, 6f, 52f, 52f);
            var frame = frameGo.GetComponent<Image>();
            frame.color = Ink;
            frame.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(frameRt, false);
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(3f, 3f);
            fillRt.offsetMax = new Vector2(-3f, -3f);
            var fill = fillGo.GetComponent<Image>();
            fill.color = Plugin.ColorValue;
            fill.raycastTarget = false;

            var hex = NewText(section, "InfoColourHex", 76f, 10f, 120f, 44f);
            hex.fontSize = 20f;
            hex.alignment = TextAlignmentOptions.MidlineRight;
            hex.color = Faded;
            hex.text = Plugin.ColorText;

            var preview = fillGo.AddComponent<ColorPreview>();
            preview.Swatch = fill;
            preview.Hex = hex;
        }

        private static void AddResetButton(Transform modSettings)
        {
            var card = modSettings.Find("Card");
            if (card == null) return;
            var old = card.Find("ButtonResetCounters");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);

            var button = MakeButton(card, "Reset counters");
            if (button == null) return;
            button.name = "ButtonResetCounters";
            TopRight((RectTransform)button.transform, 54f, 44f, 300f, 74f);
            SetLabel(button, "Reset counters", 26f);
            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.color = ButtonOrange;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(delegate
            {
                Plugin.ResetCounters();
                var reset = button.gameObject.GetComponent<ResetFlash>();
                if (reset == null) reset = button.gameObject.AddComponent<ResetFlash>();
                reset.Label = label;
                reset.Kick();
            });
        }

        // ---------------------------------------------------------------- helpers

        private static void CacheCardLook()
        {
            if (_screen == null) return;
            if (_buttonTemplate == null)
                _buttonTemplate = _screen.GetField("_buttonTemplate", BindingFlags.Static | BindingFlags.NonPublic) != null
                    ? _screen.GetField("_buttonTemplate", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) as Button
                    : null;
            if (_paperStyle == null)
                _paperStyle = _screen.GetField("_paperStyle", BindingFlags.Static | BindingFlags.NonPublic) != null
                    ? _screen.GetField("_paperStyle", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) as TextMeshProUGUI
                    : null;
        }

        /// <summary>RevaMP's own button (the game's ButtonBack prefab), styled the way NewButton does it.</summary>
        private static Button MakeButton(Transform parent, string label)
        {
            if (_buttonTemplate == null) return null;
            var go = UnityEngine.Object.Instantiate(_buttonTemplate.gameObject, parent, false);
            go.name = "Button " + label;
            var button = go.GetComponent<Button>();
            if (button == null) return null;
            foreach (var c in go.GetComponentsInChildren<languagetext>(true)) UnityEngine.Object.DestroyImmediate(c);
            var icon = go.transform.Find("Image");
            if (icon != null) icon.gameObject.SetActive(false);
            var colours = button.colors;
            colours.disabledColor = new Color(.86f, .84f, .78f, 1f);
            button.colors = colours;
            button.interactable = true;
            return button;
        }

        private static void SetLabel(Button button, string text, float size)
        {
            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label == null) return;
            label.text = text;
            label.color = ButtonGrey;
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = 10f;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        private static TextMeshProUGUI NewText(Transform parent, string name, float right, float top, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            if (_paperStyle != null)
            {
                text.font = _paperStyle.font;
                text.fontSharedMaterial = _paperStyle.fontSharedMaterial;
            }
            else
            {
                var style = parent.GetComponentInChildren<TextMeshProUGUI>(true);
                if (style != null)
                {
                    text.font = style.font;
                    text.fontSharedMaterial = style.fontSharedMaterial;
                }
            }
            text.raycastTarget = false;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            TopRight((RectTransform)go.transform, right, top, w, h);
            return text;
        }

        private static Slider MakeSlider(Transform parent, string name, float right, float top, float width, float height,
            float min, float max, bool whole, Sprite gradient, out Image fill, out RectTransform handle)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            TopRight(rt, right, top, width, height);

            var trackGo = new GameObject("Track", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(rt, false);
            var track = (RectTransform)trackGo.transform;
            track.anchorMin = new Vector2(0f, .5f);
            track.anchorMax = new Vector2(1f, .5f);
            track.pivot = new Vector2(.5f, .5f);
            track.sizeDelta = new Vector2(0f, Mathf.Clamp(height * 0.42f, 8f, 18f));
            track.anchoredPosition = Vector2.zero;
            var trackImage = trackGo.GetComponent<Image>();
            trackImage.color = gradient != null ? new Color32(0x3C, 0x3C, 0x3C, 0xB0) : new Color32(0xCF, 0xC4, 0xA6, 0xFF);
            trackImage.raycastTarget = true;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(track, false);
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(2f, 2f);
            fillRt.offsetMax = new Vector2(-2f, -2f);
            fill = fillGo.GetComponent<Image>();
            if (gradient != null)
            {
                fill.sprite = gradient;
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                fill.color = Color.white;
            }
            else
            {
                fill.color = new Color32(0x8A, 0x7D, 0x5A, 0xFF);
            }
            fill.raycastTarget = false;

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(rt, false);
            handle = (RectTransform)handleGo.transform;
            handle.anchorMin = handle.anchorMax = new Vector2(0f, .5f);
            handle.pivot = new Vector2(.5f, .5f);
            float grip = Mathf.Min(height - 4f, 34f);
            handle.sizeDelta = new Vector2(14f, grip - height);
            var handleImage = handleGo.GetComponent<Image>();
            handleImage.color = new Color32(0x28, 0x28, 0x28, 0xFF);
            handleImage.raycastTarget = true;

            var slider = go.GetComponent<Slider>();
            slider.fillRect = null;               // the gradient is drawn by the row itself
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = whole;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.value = min;
            return slider;
        }

        private static void TopRight(RectTransform rt, float right, float top, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-right, -top);
            rt.sizeDelta = new Vector2(width, height);
        }

        private static Sprite[] _gradients;

        private static Sprite GradientSprite(int channel)
        {
            if (_gradients == null) _gradients = new Sprite[3];
            if (_gradients[channel] != null) return _gradients[channel];

            const int width = 128;
            var texture = new Texture2D(width, 1, TextureFormat.RGBA32, false);
            texture.name = "InfoDisplayGradient" + channel;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            Color target = channel == 0 ? new Color(0.95f, 0.10f, 0.05f)
                : channel == 1 ? new Color(0.05f, 0.80f, 0.10f)
                : new Color(0.05f, 0.28f, 1.00f);
            Color dark = new Color(0.12f, 0.12f, 0.12f);
            for (int i = 0; i < width; i++)
                texture.SetPixel(i, 0, Color.Lerp(dark, target, i / (float)(width - 1)));
            texture.Apply();

            var sprite = Sprite.Create(texture, new Rect(0f, 0f, width, 1f), new Vector2(.5f, .5f), 100f);
            sprite.name = texture.name;
            _gradients[channel] = sprite;
            return sprite;
        }

        // ---------------------------------------------------------------- the row components

        /// <summary>
        /// The 16:9 preview in the Position row: the small overlay plate can be dragged (or the box
        /// clicked) to place the overlay anywhere, which writes Position = Custom and the two
        /// normalised anchors. The preset buttons keep the exact edge placement, margin included; a
        /// custom position is the centre of the text block at the chosen fraction of the screen.
        /// </summary>
        private sealed class FreePositionBox : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
        {
            public ConfigEntryBase PositionEntry;
            public ConfigEntry<float> AnchorX;
            public ConfigEntry<float> AnchorY;
            public ConfigEntry<float> Margin;
            public ConfigEntry<float> FontSize;
            public RectTransform Box;
            public RectTransform Chip;
            public TMP_Text ChipText;

            private bool _saving;
            private Plugin.HudPosition _lastPlace = (Plugin.HudPosition)(-1);
            private float _lastX = -1f, _lastY = -1f, _lastMargin = -1f, _lastSize = -1f;
            private Color _lastColor;

            private void Update()
            {
                if (PositionEntry == null) return;
                var place = (Plugin.HudPosition)PositionEntry.BoxedValue;
                float x = AnchorX != null ? AnchorX.Value : 0.5f;
                float y = AnchorY != null ? AnchorY.Value : 0.5f;
                float margin = Margin != null ? Margin.Value : 12f;
                float size = FontSize != null ? FontSize.Value : 22f;
                if (place == _lastPlace && x == _lastX && y == _lastY && margin == _lastMargin &&
                    size == _lastSize && Plugin.ColorValue == _lastColor) return;
                Refresh();
            }

            internal void Refresh()
            {
                if (Box == null || Chip == null || PositionEntry == null) return;
                var place = (Plugin.HudPosition)PositionEntry.BoxedValue;
                float margin = Margin != null ? Mathf.Clamp(Margin.Value, 0f, 160f) : 12f;
                float nx, ny;
                Vector2 pivot;
                switch (place)
                {
                    case Plugin.HudPosition.TopRight:
                        nx = 1f - margin / 1920f; ny = margin / 1080f; pivot = new Vector2(1f, 1f); break;
                    case Plugin.HudPosition.BottomLeft:
                        nx = margin / 1920f; ny = 1f - margin / 1080f; pivot = new Vector2(0f, 0f); break;
                    case Plugin.HudPosition.BottomRight:
                        nx = 1f - margin / 1920f; ny = 1f - margin / 1080f; pivot = new Vector2(1f, 0f); break;
                    case Plugin.HudPosition.TopCenter:
                        nx = 0.5f; ny = margin / 1080f; pivot = new Vector2(0.5f, 1f); break;
                    case Plugin.HudPosition.BottomCenter:
                        nx = 0.5f; ny = 1f - margin / 1080f; pivot = new Vector2(0.5f, 0f); break;
                    case Plugin.HudPosition.Custom:
                        nx = AnchorX != null ? Mathf.Clamp01(AnchorX.Value) : 0.5f;
                        ny = AnchorY != null ? Mathf.Clamp01(AnchorY.Value) : 0.5f;
                        pivot = new Vector2(0.5f, 0.5f); break;
                    default:
                        nx = margin / 1920f; ny = margin / 1080f; pivot = new Vector2(0f, 1f); break;
                }

                float scale = Mathf.Clamp((FontSize != null ? FontSize.Value : 22f) / 22f, 0.7f, 1.5f);
                Vector2 size = new Vector2(112f * scale, 46f * scale);

                // the plate's four corners stay inside the screen preview, so it can never be
                // dragged (or configured) partly outside the screen
                if (place == Plugin.HudPosition.Custom)
                {
                    float halfW = size.x * 0.5f / Mathf.Max(1f, Box.rect.width);
                    float halfH = size.y * 0.5f / Mathf.Max(1f, Box.rect.height);
                    nx = Mathf.Clamp(nx, halfW, 1f - halfW);
                    ny = Mathf.Clamp(ny, halfH, 1f - halfH);
                }

                Chip.anchorMin = Chip.anchorMax = new Vector2(nx, 1f - ny);
                Chip.pivot = pivot;
                Chip.anchoredPosition = Vector2.zero;
                Chip.sizeDelta = size;
                if (ChipText != null)
                {
                    ChipText.fontSize = 13f * scale;
                    Color colour = Plugin.ColorValue;
                    if (ChipText.color != colour) ChipText.color = colour;
                }

                _lastPlace = place;
                _lastX = AnchorX != null ? AnchorX.Value : 0.5f;
                _lastY = AnchorY != null ? AnchorY.Value : 0.5f;
                _lastMargin = Margin != null ? Margin.Value : 12f;
                _lastSize = FontSize != null ? FontSize.Value : 22f;
                _lastColor = Plugin.ColorValue;
            }

            public void OnPointerDown(PointerEventData eventData)
            {
                if (PositionEntry == null) return;
                _saving = true;
                PositionEntry.ConfigFile.SaveOnConfigSet = false;
                ApplyAt(eventData.position);
            }

            public void OnPointerUp(PointerEventData eventData) { Flush(); }

            public void OnDrag(PointerEventData eventData) { ApplyAt(eventData.position); }

            private void OnDisable() { Flush(); }

            private void Flush()
            {
                if (!_saving) return;
                _saving = false;
                if (PositionEntry == null) return;
                try
                {
                    PositionEntry.ConfigFile.SaveOnConfigSet = true;
                    PositionEntry.ConfigFile.Save();
                }
                catch { }
            }

            /// <summary>Screen point to normalised position; the pointer handlers and the tests both use it.</summary>
            internal void ApplyAt(Vector2 screenPoint)
            {
                if (Box == null || PositionEntry == null || AnchorX == null || AnchorY == null) return;
                Vector2 local;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Box, screenPoint, null, out local)) return;
                Rect rect = Box.rect;
                float nx = Mathf.Clamp01((local.x - rect.xMin) / Mathf.Max(1f, rect.width));
                float ny = Mathf.Clamp01((local.y - rect.yMin) / Mathf.Max(1f, rect.height));

                // keep the plate's four corners inside the preview: the position is its centre
                Vector2 size = Chip != null ? Chip.sizeDelta : new Vector2(112f, 46f);
                float halfW = Mathf.Min(0.5f, size.x * 0.5f / Mathf.Max(1f, rect.width));
                float halfH = Mathf.Min(0.5f, size.y * 0.5f / Mathf.Max(1f, rect.height));
                nx = Mathf.Clamp(nx, halfW, 1f - halfW);
                ny = Mathf.Clamp(ny, halfH, 1f - halfH);

                PositionEntry.BoxedValue = Plugin.HudPosition.Custom;
                AnchorX.BoxedValue = nx;
                AnchorY.BoxedValue = 1f - ny;
                Refresh();
            }
        }

        /// <summary>The six presets; the chosen one is green, the rest grey.</summary>
        private sealed class PositionPicker : MonoBehaviour
        {
            public ConfigEntryBase Entry;
            public Button[] Buttons;
            public Plugin.HudPosition[] Values;
            private object _last;

            private void Update()
            {
                object value = Entry != null ? Entry.BoxedValue : null;
                if (value != null && value.Equals(_last)) return;
                _last = value;
                Refresh();
            }

            internal void Refresh()
            {
                if (Entry == null || Buttons == null) return;
                object value = Entry.BoxedValue;
                _last = value;
                for (int i = 0; i < Buttons.Length; i++)
                {
                    if (Buttons[i] == null) continue;
                    var label = Buttons[i].GetComponentInChildren<TextMeshProUGUI>(true);
                    if (label == null) continue;
                    bool on = Values[i].Equals(value);
                    label.color = on ? ButtonGreen : ButtonGrey;
                }
            }
        }

        /// <summary>Three 0-255 sliders writing one #RRGGBB text entry.</summary>
        private sealed class ColorSliders : MonoBehaviour
        {
            public ConfigEntry<string> Entry;
            public Slider[] Sliders;
            public TMP_Text[] Values;
            public Image[] Fills;
            private string _last;

            private void Update()
            {
                if (Entry == null) return;
                string text = Entry.Value;
                if (text == _last) return;
                Sync();
            }

            internal void Sync()
            {
                if (Entry == null || Sliders == null) return;
                string text = Entry.Value;
                _last = text;
                var colour = Plugin.ParseColor(text);
                int r = Mathf.RoundToInt(colour.r * 255f);
                int g = Mathf.RoundToInt(colour.g * 255f);
                int b = Mathf.RoundToInt(colour.b * 255f);
                if (Sliders[0] != null && Mathf.Abs(Sliders[0].value - r) > 0.01f) Sliders[0].SetValueWithoutNotify(r);
                if (Sliders[1] != null && Mathf.Abs(Sliders[1].value - g) > 0.01f) Sliders[1].SetValueWithoutNotify(g);
                if (Sliders[2] != null && Mathf.Abs(Sliders[2].value - b) > 0.01f) Sliders[2].SetValueWithoutNotify(b);
                Show(r, g, b);
            }

            internal void Push()
            {
                if (Sliders == null) return;
                int r = Mathf.RoundToInt(Sliders[0].value);
                int g = Mathf.RoundToInt(Sliders[1].value);
                int b = Mathf.RoundToInt(Sliders[2].value);
                Show(r, g, b);
                Plugin.SetColor(r, g, b);
                _last = Plugin.ColorHex.Value;
            }

            private void Show(int r, int g, int b)
            {
                if (Values != null)
                {
                    if (Values[0] != null) Values[0].text = r.ToString(CultureInfo.InvariantCulture);
                    if (Values[1] != null) Values[1].text = g.ToString(CultureInfo.InvariantCulture);
                    if (Values[2] != null) Values[2].text = b.ToString(CultureInfo.InvariantCulture);
                }
                if (Fills != null)
                {
                    if (Fills[0] != null) Fills[0].fillAmount = r / 255f;
                    if (Fills[1] != null) Fills[1].fillAmount = g / 255f;
                    if (Fills[2] != null) Fills[2].fillAmount = b / 255f;
                }
            }
        }

        /// <summary>A ranged float entry as a slider with its number beside it.</summary>
        private sealed class NumberSlider : MonoBehaviour
        {
            public ConfigEntry<float> Entry;
            public Slider Slider;
            public TMP_Text Value;
            public Image Fill;
            private float _last = float.NaN;

            private void Update()
            {
                if (Entry == null || Slider == null) return;
                float value = Number(Entry.Value);
                if (Mathf.Abs(_last - value) > 0.01f) Sync();
            }

            internal void Sync()
            {
                if (Entry == null || Slider == null) return;
                float value = Number(Entry.Value);
                _last = value;
                if (Mathf.Abs(Slider.value - value) > 0.01f) Slider.SetValueWithoutNotify(value);
                Show(value);
            }

            internal void Push()
            {
                if (Entry == null || Slider == null) return;
                float value = Mathf.Round(Slider.value);
                Show(value);
                if (Mathf.Abs(Entry.Value - value) > 0.001f) Entry.BoxedValue = value;
                _last = value;
            }

            private void Show(float value)
            {
                if (Value != null)
                {
                    string text = Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture);
                    if (Value.text != text) Value.text = text;
                }
                if (Fill != null && Slider != null)
                    Fill.fillAmount = Mathf.InverseLerp(Slider.minValue, Slider.maxValue, value);
            }

            private static float Number(float value)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) return 0f;
                return value;
            }
        }

        /// <summary>
        /// A dragged slider changes its value many times a second and BepInEx writes the config file on
        /// every set: hold the write until the drag ends, then write once.
        /// </summary>
        private sealed class DragSaver : MonoBehaviour, IBeginDragHandler, IEndDragHandler
        {
            public ConfigEntryBase Entry;
            private bool _dragging;

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (Entry == null) return;
                _dragging = true;
                Entry.ConfigFile.SaveOnConfigSet = false;
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                Flush();
            }

            private void OnDisable()
            {
                Flush();
            }

            private void Flush()
            {
                if (!_dragging) return;
                _dragging = false;
                if (Entry == null) return;
                try
                {
                    Entry.ConfigFile.SaveOnConfigSet = true;
                    Entry.ConfigFile.Save();
                }
                catch { }
            }
        }

        /// <summary>The swatch and hex in the TEXT section header, kept in step with the config.</summary>
        private sealed class ColorPreview : MonoBehaviour
        {
            public Image Swatch;
            public TMP_Text Hex;
            private string _last;

            private void Update()
            {
                var colour = Plugin.ColorValue;
                if (Swatch != null && Swatch.color != colour) Swatch.color = colour;
                if (Hex == null) return;
                string hex = Plugin.ColorText;
                if (hex == _last) return;
                _last = hex;
                Hex.text = hex;
            }
        }

        /// <summary>Shows "Counters reset" for a moment after the button is pressed.</summary>
        private sealed class ResetFlash : MonoBehaviour
        {
            public TMP_Text Label;
            private float _until;

            internal void Kick()
            {
                _until = Time.unscaledTime + 1.5f;
                if (Label != null) Label.text = "Counters reset";
            }

            private void Update()
            {
                if (Time.unscaledTime < _until) return;
                if (Label != null) Label.text = "Reset counters";
                Destroy(this);
            }
        }
    }
}
