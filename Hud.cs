using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InfoDisplay
{
    /// <summary>
    /// The overlay: a screen-space Canvas with one TextMeshPro label, anchored to one of six screen
    /// positions and outlined in black so it reads over both the night and a bright noon sky.
    ///
    /// It is built like MoreStrength's ticker and RevaMP's own runner: the game destroys BepInEx's
    /// manager object (and any plain DontDestroyOnLoad object) when a scene loads, so this component
    /// uses HideFlags.HideAndDontSave and re-creates itself from a static sceneLoaded handler if the
    /// game wipes it anyway.
    ///
    /// Cost: one Update (a clock comparison and, four times a second, a few field reads), and the
    /// label is rewritten only when a number actually changed. TMP rebuilds its mesh only on that
    /// change; nothing is allocated per frame and the canvas is disabled entirely in menus, so a
    /// paused game draws nothing at all.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public class Hud : MonoBehaviour
    {
        private static Hud _instance;
        private static bool _hooked;

        internal static void Install()
        {
            if (!_hooked)
            {
                _hooked = true;
                SceneManager.sceneLoaded += OnSceneLoaded;
                SceneManager.sceneUnloaded += OnSceneUnloaded;
            }
            Ensure();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) { Ensure(); }

        private static void OnSceneUnloaded(Scene scene) { State.Flush(); State.ForgetNewWorld(); }

        private static void Ensure()
        {
            if (_instance != null) return;
            var host = new GameObject("InfoDisplay");
            host.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<Hud>();
        }

        private void Awake()
        {
            _instance = this;
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(_instance, this)) _instance = null;
        }

        private Canvas _canvas;
        private RectTransform _root;
        private TextMeshProUGUI _text;
        private TextMeshProUGUI[] _outline;

        private float _next;
        private float _nextFontTry;
        private string _shown = "";
        private readonly StringBuilder _sb = new StringBuilder(96);

        private float _size = -1f;
        private float _margin = -1f;
        private float _anchorX = -1f;
        private float _anchorY = -1f;
        private bool _needResize;
        private Color _color = new Color(0f, 0f, 0f, 0f);
        private Plugin.HudPosition _place = (Plugin.HudPosition)(-1);
        private bool _outlineOn = false;

        // Day tracking: the cycle's t counts seconds into the current day and resets at the wrap.
        private napszakvaltakozas _cycle;
        private float _lastT = float.NaN;
        private int _worldSerial = -1;

        private void Update()
        {
            bool world = InWorld();
            bool show = world && Plugin.Enabled.Value && !MenuOpen();

            if (_canvas == null)
            {
                if (!world) return;
                // no point scanning for a TextMeshPro font every frame if the game has none yet
                if (Time.unscaledTime < _nextFontTry) return;
                _nextFontTry = Time.unscaledTime + 1f;
                Build();
            }
            if (_canvas == null) return;
            if (_canvas.enabled != show) _canvas.enabled = show;

            if (!world)
            {
                _cycle = null;
                _lastT = float.NaN;
                return;
            }

            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.25f;

            State.Tick();
            if (_worldSerial != State.WorldSerial)
            {
                _worldSerial = State.WorldSerial;
                _cycle = null;
                _lastT = float.NaN;
            }
            TrackDay();
            if (show) Refresh();
        }

        // ---------------------------------------------------------------- building

        private static TMP_FontAsset ResolveFont()
        {
            TMP_FontAsset font = null;
            try { font = TMP_Settings.defaultFontAsset; }
            catch { }
            if (font != null) return font;

            var texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null && texts[i].font != null) return texts[i].font;
            }
            return null;
        }

        private void Build()
        {
            TMP_FontAsset font = ResolveFont();
            if (font == null)
            {
                Plugin.Log.LogWarning("no TextMeshPro font found yet; the overlay will retry");
                return;
            }

            var canvasGo = new GameObject("InfoDisplayCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            canvasGo.layer = 5;
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 30000;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var rootGo = new GameObject("Overlay", typeof(RectTransform));
            rootGo.transform.SetParent(canvasGo.transform, false);
            _root = (RectTransform)rootGo.transform;
            _root.anchorMin = _root.anchorMax = new Vector2(0f, 1f);
            _root.pivot = new Vector2(0f, 1f);
            _root.sizeDelta = new Vector2(100f, 100f);

            // Eight dark copies of the text, one per direction, make an outline that does not depend
            // on a shader variant (the game's TMP material is a shared, stripped one).
            _outline = new TextMeshProUGUI[8];
            for (int i = 0; i < 8; i++) _outline[i] = NewLabel(_root, "Outline" + i, font, new Color(0f, 0f, 0f, 0.9f));
            _text = NewLabel(_root, "Text", font, Color.white);

            _size = -1f;
            _margin = -1f;
            _anchorX = -1f;
            _anchorY = -1f;
            _place = (Plugin.HudPosition)(-1);
            _color = new Color(0f, 0f, 0f, 0f);
            _outlineOn = false;
            _shown = "";
            ApplyOutline();
        }

        private static TextMeshProUGUI NewLabel(RectTransform parent, string name, TMP_FontAsset font, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.layer = 5;
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var text = go.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.color = color;
            text.raycastTarget = false;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.enableAutoSizing = false;
            text.richText = false;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.margin = Vector4.zero;
            return text;
        }

        // ---------------------------------------------------------------- per-refresh work

        private void TrackDay()
        {
            if (_cycle == null)
            {
                _cycle = FindObjectOfType<napszakvaltakozas>();
                _lastT = float.NaN;
            }
            if (_cycle == null) return;

            float t = _cycle.t;
            float length = _cycle.dt + _cycle.nt;
            if (length <= 0f) length = 600f;

            // the cycle's t runs 0..length and is reset at dawn: a big drop is a new day
            if (!float.IsNaN(_lastT) && t < _lastT - length * 0.5f)
            {
                Plugin.Day++;
                State.MarkDirty();
                Plugin.Log.LogInfo("a new day: " + Plugin.Day);
            }
            _lastT = t;
        }

        private string Compose()
        {
            _sb.Length = 0;
            if (Plugin.ShowDays.Value)
                _sb.Append("Day ").Append(Plugin.Day).Append('\n');
            if (Plugin.ShowDistance.Value)
                _sb.Append("Distance: ").Append(Km().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append(" km\n");
            if (Plugin.ShowDeaths.Value)
                _sb.Append("Deaths: ").Append(Plugin.Deaths).Append('\n');
            if (Plugin.ShowMunkas.Value)
                _sb.Append("Munkas: ").Append(Plugin.MunkasKilled).Append('\n');
            if (Plugin.ShowRabbits.Value)
                _sb.Append("Rabbits: ").Append(Plugin.RabbitsKilled).Append('\n');
            if (_sb.Length == 0) return "";
            return _sb.ToString(0, _sb.Length - 1);
        }

        /// <summary>The km driven in this world: saveproperties.driven is what the save screen prints.</summary>
        private static float Km()
        {
            var data = savedatascript.s;
            if (data != null && data.data != null && data.data.properties != null)
            {
                float km = data.data.properties.driven;
                if (!float.IsNaN(km) && !float.IsInfinity(km) && km > 0f) return km;
            }
            return 0f;
        }

        private void Refresh()
        {
            if (_text == null) return;

            // geometry and colour only when one of them changed
            float size = Number(Plugin.FontSize.Value, 22f, 8f, 96f);
            if (size != _size)
            {
                _size = size;
                _text.fontSize = size;
                if (_outline != null) for (int i = 0; i < _outline.Length; i++) _outline[i].fontSize = size;
                PlaceOutline();
                _needResize = true;
            }
            Color colour = Plugin.ColorValue;
            if (colour != _color)
            {
                _color = colour;
                _text.color = colour;
            }
            float margin = Number(Plugin.Margin.Value, 12f, 0f, 160f);
            Plugin.HudPosition place = Plugin.Position.Value;
            float anchorX = 0.5f;
            float anchorY = 0.5f;
            if (place == Plugin.HudPosition.Custom)
            {
                anchorX = Number(Plugin.AnchorX.Value, 0.5f, 0f, 1f);
                anchorY = Number(Plugin.AnchorY.Value, 0.5f, 0f, 1f);
            }
            if (margin != _margin || place != _place || anchorX != _anchorX || anchorY != _anchorY)
            {
                _margin = margin;
                _anchorX = anchorX;
                _anchorY = anchorY;
                _place = place;
                Place();
            }
            if (Plugin.Outline.Value != _outlineOn) ApplyOutline();

            string text = Compose();
            if (text != _shown)
            {
                _shown = text;
                _text.text = text;
                if (_outline != null) for (int i = 0; i < _outline.Length; i++) _outline[i].text = text;
                _needResize = true;
            }
            if (_needResize)
            {
                _needResize = false;
                Resize();
            }
            if (_place == Plugin.HudPosition.Custom) ClampCustom();
        }

        /// <summary>
        /// A free position is the centre of the block, so near an edge part of it would hang off the
        /// screen at a large font size. Nudge it back until all four corners are on screen.
        /// </summary>
        private void ClampCustom()
        {
            var parent = _root != null ? _root.parent as RectTransform : null;
            if (parent == null || _root == null) return;
            float width = parent.rect.width;
            float height = parent.rect.height;
            if (width <= 1f || height <= 1f) return;
            float halfW = _root.sizeDelta.x * 0.5f;
            float halfH = _root.sizeDelta.y * 0.5f;
            float ax = _root.anchorMin.x;
            float ay = _root.anchorMin.y;
            float cx = Mathf.Clamp(ax * width, Mathf.Min(halfW, width * 0.5f), Mathf.Max(width - halfW, width * 0.5f));
            float cy = Mathf.Clamp(ay * height, Mathf.Min(halfH, height * 0.5f), Mathf.Max(height - halfH, height * 0.5f));
            _root.anchoredPosition = new Vector2(cx - ax * width, cy - ay * height);
        }

        /// <summary>Anchors the label to its corner and points the text at the right edge.</summary>
        private void Place()
        {
            Vector2 anchor, pivot, offset;
            TextAlignmentOptions align;
            float m = _margin;
            switch (_place)
            {
                case Plugin.HudPosition.TopRight:
                    anchor = new Vector2(1f, 1f); pivot = new Vector2(1f, 1f); offset = new Vector2(-m, -m);
                    align = TextAlignmentOptions.TopRight; break;
                case Plugin.HudPosition.BottomLeft:
                    anchor = new Vector2(0f, 0f); pivot = new Vector2(0f, 0f); offset = new Vector2(m, m);
                    align = TextAlignmentOptions.BottomLeft; break;
                case Plugin.HudPosition.BottomRight:
                    anchor = new Vector2(1f, 0f); pivot = new Vector2(1f, 0f); offset = new Vector2(-m, m);
                    align = TextAlignmentOptions.BottomRight; break;
                case Plugin.HudPosition.TopCenter:
                    anchor = new Vector2(0.5f, 1f); pivot = new Vector2(0.5f, 1f); offset = new Vector2(0f, -m);
                    align = TextAlignmentOptions.Top; break;
                case Plugin.HudPosition.BottomCenter:
                    anchor = new Vector2(0.5f, 0f); pivot = new Vector2(0.5f, 0f); offset = new Vector2(0f, m);
                    align = TextAlignmentOptions.Bottom; break;
                case Plugin.HudPosition.Custom:
                    anchor = new Vector2(_anchorX, 1f - _anchorY); pivot = new Vector2(0.5f, 0.5f); offset = Vector2.zero;
                    align = TextAlignmentOptions.Center; break;
                default:
                    anchor = new Vector2(0f, 1f); pivot = new Vector2(0f, 1f); offset = new Vector2(m, -m);
                    align = TextAlignmentOptions.TopLeft; break;
            }
            _root.anchorMin = _root.anchorMax = anchor;
            _root.pivot = pivot;
            _root.anchoredPosition = offset;
            _text.alignment = align;
            if (_outline != null) for (int i = 0; i < _outline.Length; i++) _outline[i].alignment = align;
            PlaceOutline();
        }

        private void Resize()
        {
            Vector2 size = _text.GetPreferredValues();
            if (float.IsNaN(size.x) || float.IsNaN(size.y)) return;
            _root.sizeDelta = new Vector2(Mathf.Ceil(size.x) + 4f, Mathf.Ceil(size.y) + 4f);
        }

        /// <summary>
        /// The eight dark copies that make the outline, and the switch that shows or hides them. They
        /// are offset in the root's own space so the text stays exactly on the chosen corner.
        /// </summary>
        private void ApplyOutline()
        {
            if (_text == null || _outline == null) return;
            bool on = Plugin.Outline.Value;
            _outlineOn = on;
            for (int i = 0; i < _outline.Length; i++)
            {
                if (_outline[i] == null) continue;
                if (_outline[i].gameObject.activeSelf != on) _outline[i].gameObject.SetActive(on);
            }
            if (on) PlaceOutline();
        }

        private void PlaceOutline()
        {
            if (_outline == null) return;
            float d = Mathf.Clamp(_size / 12f, 1.5f, 4f);
            float[] dx = { -d, d, 0f, 0f, -d, -d, d, d };
            float[] dy = { 0f, 0f, -d, d, -d, d, -d, d };
            for (int i = 0; i < _outline.Length; i++)
            {
                if (_outline[i] == null) continue;
                var rt = (RectTransform)_outline[i].transform;
                rt.offsetMin = new Vector2(dx[i], dy[i]);
                rt.offsetMax = new Vector2(dx[i], dy[i]);
            }
        }

        // ---------------------------------------------------------------- world/menu state

        private static bool InWorld()
        {
            var game = mainscript.s;
            return game != null && game.player != null;
        }

        /// <summary>
        /// True while the game itself has a menu up: its own SomeMenuOpen() covers the pause menu, the
        /// dev console and a focused multiplayer menu; the objects cover the pause menu's save/load,
        /// settings and inventory panels. RevaMP's mod list and this mod's settings card are opened
        /// from those, so they are covered too.
        /// </summary>
        private static bool MenuOpen()
        {
            var game = mainscript.s;
            if (game != null && game.SomeMenuOpen()) return true;
            var menu = menuhandler.s;
            if (menu == null) return false;
            return Active(menu.Menu) || Active(menu.SaveLoadObject) || Active(menu.SettingsObject) || Active(menu.GInventory);
        }

        private static bool Active(GameObject go)
        {
            return go != null && go.activeInHierarchy;
        }

        private static float Number(float value, float fallback, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return fallback;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
