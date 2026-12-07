using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Ghastly
{
    /// <summary>One line of a menu: a button (Confirm), or a setting stepped left/right (Adjust, showing Value or Slider).</summary>
    public class MenuItem
    {
        public string Label;
        public Action Confirm;
        public Action<int> Adjust;
        public Func<string> Value;
        public Func<float> Slider;   // 0..1, drawn as ten pips
        /// <summary>Set a Slider item straight to a level (0..1), from a click or drag on its pips.</summary>
        public Action<float> SetValue;
        public Func<bool> Enabled;

        public MenuItem(string label, Action confirm = null) { Label = label; Confirm = confirm; }
        public bool IsEnabled => Enabled == null || Enabled();
    }

    public class MenuPage
    {
        public string Title;
        public readonly List<MenuItem> Items = new();
        /// <summary>Esc / B on this page. Null = back to the previous page (nothing on the first one).</summary>
        public Action Back;
        public int Selected;

        public MenuPage(string title) { Title = title; }
        public MenuItem Add(MenuItem item) { Items.Add(item); return item; }
        public MenuItem Add(string label, Action confirm) => Add(new MenuItem(label, confirm));
        public bool HasValues { get { foreach (var i in Items) if (i.Value != null || i.Slider != null) return true; return false; } }
    }

    /// <summary>
    /// A stack of menu pages, shown in UI Toolkit (Resources/UI/Menus: Menu.uxml, Menu.uss and MenuTheme.tss, on a
    /// PanelRenderer and PanelSettings made in code) and driven by keyboard, gamepad (polled here, with key repeat) or mouse (pointer
    /// events on the rows). Runs on unscaled time, so it works while the game is paused. Text is the game's pixel font
    /// (PixelFont) rendered to textures. Used by <see cref="PauseMenu"/> and <see cref="TitleMenu"/>: call Tick() every Update.
    /// </summary>
    public class Menu
    {
        const string ResourceDir = "UI/Menus/";
        const int RowUnit = 2, TitleUnit = 4, HintUnit = 1;   // panel pixels per font pixel
        static readonly Dictionary<string, Texture2D> textCache = new();

        readonly Stack<MenuPage> pages = new();
        readonly GameObject host;
        PanelRenderer panel;
        VisualElement root, panelBox, title, rows, hint;
        readonly List<Row> shown = new();
        MenuPage built;
        int lastV, lastH;
        float nextV, nextH;
        bool visible;
        int openedFrame = -10;

        struct Row { public VisualElement el, value; public VisualElement[] pips; public string valueText; }

        public MenuPage Page => pages.Count > 0 ? pages.Peek() : null;
        /// <summary>The panel's root element (null until the UI has loaded), for checks from tests or eval.</summary>
        public VisualElement Root => root;
        /// <summary>Title screen layout for untitled pages: low on the right, no dimming.</summary>
        public bool LowOnScreen, NoBackdrop;

        /// <summary>Make the menu's panel under `parent` (it lives and dies with it).</summary>
        public Menu(Transform parent, string name)
        {
            host = new GameObject(name);
            host.transform.SetParent(parent, false);
            host.SetActive(false);
            panel = host.AddComponent<PanelRenderer>();
            panel.panelSettings = Settings();
            panel.visualTreeAsset = Resources.Load<VisualTreeAsset>(ResourceDir + "Menu");
            panel.RegisterUIReloadCallback(OnReload);
        }

        static PanelSettings settings;

        /// <summary>One shared panel setup for every menu, made in code: 960x540 reference, scaled with the screen height
        /// (so the pixel text stays crisp at 1080p: 2 screen pixels per panel pixel), drawn over everything.</summary>
        static PanelSettings Settings()
        {
            if (settings) return settings;
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "MenuPanelSettings";
            settings.hideFlags = HideFlags.DontSave;
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ResourceDir + "MenuTheme");
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(960, 540);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 1f;
            settings.sortingOrder = 100;
            settings.clearColor = false;
            return settings;
        }

        void OnReload(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            root = rootElement.Q("menu-root") ?? rootElement;
            panelBox = root.Q("panel");
            title = root.Q("title");
            rows = root.Q("rows");
            hint = root.Q("hint");
            built = null;   // rebuild the rows on the new tree
            Refresh();
        }

        // ---------------- Pages ----------------

        public void Open(MenuPage page) { pages.Push(page); ClampSelection(page); openedFrame = Time.frameCount; Show(true); }
        public void Reset(MenuPage page) { pages.Clear(); Open(page); }
        public void Close() { pages.Clear(); Show(false); }

        /// <summary>Return to the previous page.</summary>
        public void Pop()
        {
            if (pages.Count > 1) { pages.Pop(); Sfx.Play("title_swish", 0.25f, 1.2f, 0.03f); }
        }

        public void Back()
        {
            var p = Page;
            if (p == null) return;
            if (p.Back != null) { p.Back(); return; }
            if (pages.Count > 1) { pages.Pop(); Sfx.Play("title_swish", 0.25f, 1.2f, 0.03f); }
        }

        void Show(bool on)
        {
            if (visible == on) return;
            visible = on;
            host.SetActive(on);
            lastV = lastH = 0;
        }

        static void ClampSelection(MenuPage p)
        {
            if (p.Items.Count == 0) return;
            p.Selected = Mathf.Clamp(p.Selected, 0, p.Items.Count - 1);
            for (int n = 0; n < p.Items.Count && !p.Items[p.Selected].IsEnabled; n++) p.Selected = (p.Selected + 1) % p.Items.Count;
        }

        // ---------------- Input ----------------

        public void Tick()
        {
            var p = Page;
            if (p == null || !visible) return;
            if (Time.frameCount == openedFrame) { Refresh(); return; }   // the press that opened this page isn't for it
            if (p.Items.Count > 0)
            {
                ClampSelection(p);
                int v = Repeat(ReadVertical(), ref lastV, ref nextV);
                if (v != 0) Move(p, v);
                int h = Repeat(ReadHorizontal(), ref lastH, ref nextH);
                var item = p.Items[p.Selected];
                if (h != 0 && item.Adjust != null && item.IsEnabled) { item.Adjust(h); Sfx.Play("title_swish", 0.2f, 1.8f, 0.03f); }
                else if (ConfirmPressed()) Activate(p, p.Selected, 1);
                else if (BackPressed()) Back();
            }
            else if (BackPressed()) Back();
            Refresh();
        }

        void Activate(MenuPage p, int index, int dir)
        {
            if (p != Page || index < 0 || index >= p.Items.Count) return;
            var item = p.Items[index];
            if (!item.IsEnabled) return;
            p.Selected = index;
            if (item.Confirm != null) { Sfx.Play("kiss_pop", 0.5f, 1.1f, 0.05f); item.Confirm(); }
            else if (item.Adjust != null) { item.Adjust(dir); Sfx.Play("title_swish", 0.2f, 1.8f, 0.03f); }
        }

        void Hover(MenuPage p, int index)
        {
            if (p != Page || index == p.Selected || !p.Items[index].IsEnabled) return;
            p.Selected = index;
            Sfx.Play("title_swish", 0.18f, 1.6f, 0.05f);
        }

        void Move(MenuPage p, int dir)
        {
            int n = p.Items.Count;
            for (int step = 0; step < n; step++)
            {
                p.Selected = (p.Selected + dir + n) % n;
                if (p.Items[p.Selected].IsEnabled) break;
            }
            Sfx.Play("title_swish", 0.22f, 1.6f, 0.05f);
        }

        static int Repeat(int dir, ref int last, ref float next)
        {
            float now = Time.unscaledTime;
            if (dir != last) { last = dir; next = now + 0.38f; return dir; }
            if (dir != 0 && now >= next) { next = now + 0.11f; return dir; }
            return 0;
        }

        /// <summary>+1 = down the list.</summary>
        static int ReadVertical()
        {
            var k = Keyboard.current; var g = Gamepad.current;
            bool up = (k != null && (k.wKey.isPressed || k.upArrowKey.isPressed)) || (g != null && (g.dpad.up.isPressed || g.leftStick.ReadValue().y > 0.5f));
            bool down = (k != null && (k.sKey.isPressed || k.downArrowKey.isPressed)) || (g != null && (g.dpad.down.isPressed || g.leftStick.ReadValue().y < -0.5f));
            return up == down ? 0 : up ? -1 : 1;
        }

        static int ReadHorizontal()
        {
            var k = Keyboard.current; var g = Gamepad.current;
            bool left = (k != null && (k.aKey.isPressed || k.leftArrowKey.isPressed)) || (g != null && (g.dpad.left.isPressed || g.leftStick.ReadValue().x < -0.5f));
            bool right = (k != null && (k.dKey.isPressed || k.rightArrowKey.isPressed)) || (g != null && (g.dpad.right.isPressed || g.leftStick.ReadValue().x > 0.5f));
            return left == right ? 0 : left ? -1 : 1;
        }

        public static bool ConfirmPressed()
        {
            var k = Keyboard.current; var g = Gamepad.current;
            return (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.jKey.wasPressedThisFrame))
                || (g != null && g.buttonSouth.wasPressedThisFrame);
        }

        public static bool BackPressed()
        {
            var k = Keyboard.current; var g = Gamepad.current;
            return (k != null && (k.escapeKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame))
                || (g != null && g.buttonEast.wasPressedThisFrame);
        }

        // ---------------- View ----------------

        /// <summary>Bring the UI in line with the page: rebuild the rows when the page changed, then update selection and values.</summary>
        public void Refresh()
        {
            var p = Page;
            if (root == null || p == null) return;
            // LowOnScreen / NoBackdrop are for the first, untitled page (the title screen's list under the logo);
            // titled sub-pages (options, level select) are taller, so they centre over a dimmed screen.
            bool low = LowOnScreen && string.IsNullOrEmpty(p.Title);
            root.EnableInClassList("menu-root--low", low);
            root.EnableInClassList("menu-root--no-backdrop", NoBackdrop && low);
            if (built != p) Build(p);

            for (int i = 0; i < shown.Count; i++)
            {
                var item = p.Items[i];
                var row = shown[i];
                row.el.EnableInClassList("menu-row--selected", i == p.Selected && item.IsEnabled);
                row.el.EnableInClassList("menu-row--disabled", !item.IsEnabled);
                if (item.Value != null)
                {
                    string v = item.Value();
                    if (v != row.valueText) { SetText(row.value, v, RowUnit); row.valueText = v; shown[i] = row; }
                }
                if (item.Slider != null)
                {
                    float s = Mathf.Clamp01(item.Slider());
                    for (int b = 0; b < row.pips.Length; b++) row.pips[b].EnableInClassList("menu-pip--on", s * 10f > b + 0.01f);
                }
            }
        }

        void Build(MenuPage p)
        {
            built = p;
            shown.Clear();
            rows.Clear();
            bool wide = p.HasValues;
            panelBox.EnableInClassList("menu-panel--wide", wide);
            title.style.display = string.IsNullOrEmpty(p.Title) ? DisplayStyle.None : DisplayStyle.Flex;
            if (!string.IsNullOrEmpty(p.Title)) SetText(title, p.Title, TitleUnit);
            SetText(hint, Gamepad.current != null ? "A SELECT   B BACK" : "ENTER SELECT   ESC BACK", HintUnit);

            for (int i = 0; i < p.Items.Count; i++)
            {
                var item = p.Items[i];
                int index = i;
                var row = new Row { el = new VisualElement() };
                row.el.AddToClassList("menu-row");
                if (!wide) row.el.AddToClassList("menu-row--centred");

                var left = new VisualElement();
                left.AddToClassList("menu-row__left");
                left.pickingMode = PickingMode.Ignore;
                var marker = new VisualElement();
                marker.AddToClassList("px-text");
                marker.AddToClassList("menu-row__marker");
                marker.pickingMode = PickingMode.Ignore;
                SetText(marker, "*", 1);
                var label = new VisualElement();
                label.AddToClassList("px-text");
                label.AddToClassList("menu-row__label");
                label.pickingMode = PickingMode.Ignore;
                SetText(label, item.Label, RowUnit);
                left.Add(marker);
                left.Add(label);
                row.el.Add(left);

                if (item.Slider != null)
                {
                    var bar = new VisualElement();
                    bar.AddToClassList("menu-slider");
                    if (item.SetValue != null) HookSlider(bar, p, index);
                    else bar.pickingMode = PickingMode.Ignore;
                    row.pips = new VisualElement[10];
                    for (int b = 0; b < 10; b++)
                    {
                        var pip = new VisualElement();
                        pip.AddToClassList("menu-pip");
                        pip.pickingMode = PickingMode.Ignore;
                        bar.Add(pip);
                        row.pips[b] = pip;
                    }
                    row.el.Add(bar);
                }
                else if (item.Value != null)
                {
                    row.value = new VisualElement();
                    row.value.AddToClassList("px-text");
                    row.value.AddToClassList("menu-row__value");
                    row.value.pickingMode = PickingMode.Ignore;
                    row.el.Add(row.value);
                }
                row.pips ??= Array.Empty<VisualElement>();

                row.el.RegisterCallback<PointerEnterEvent>(_ => Hover(p, index));
                row.el.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 0) Activate(p, index, 1);
                    else if (e.button == 1 && p.Items[index].Adjust != null) Activate(p, index, -1);
                });
                rows.Add(row.el);
                shown.Add(row);
            }
        }

        /// <summary>Click a pip to set the level there (left of the first pip = 0), or drag along the bar.</summary>
        void HookSlider(VisualElement bar, MenuPage p, int index)
        {
            void SetFrom(Vector2 local)
            {
                var item = p.Items[index];
                if (p != Page || !item.IsEnabled) return;
                // Pips start after the bar's left padding; each is its left margin plus its width.
                float margin = bar.childCount > 0 ? bar[0].resolvedStyle.marginLeft : 2f;
                float pip = bar.childCount > 0 ? bar[0].layout.width + margin : 10f;
                float x = local.x - bar.resolvedStyle.paddingLeft - margin;   // 0 at the first pip's left edge
                float level = Mathf.Clamp(Mathf.FloorToInt(x / pip) + 1, 0, 10) / 10f;
                if (Mathf.Approximately(level, item.Slider())) return;
                item.SetValue(level);
                Sfx.Play("title_swish", 0.2f, 1.4f + level * 0.6f, 0f);
            }
            bar.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                p.Selected = index;
                bar.CapturePointer(e.pointerId);
                SetFrom(e.localPosition);
                e.StopPropagation();   // not the row's click, which steps the level up
            });
            bar.RegisterCallback<PointerMoveEvent>(e => { if (bar.HasPointerCapture(e.pointerId)) SetFrom(e.localPosition); });
            bar.RegisterCallback<PointerUpEvent>(e => { if (bar.HasPointerCapture(e.pointerId)) bar.ReleasePointer(e.pointerId); });
        }

        /// <summary>Show `text` in the pixel font on an element: its background is the rendered text, sized `unit` panel pixels per font pixel.</summary>
        static void SetText(VisualElement el, string text, int unit)
        {
            var t = Text(text);
            el.style.backgroundImage = new StyleBackground(t);
            el.style.width = t.width * unit;
            el.style.height = t.height * unit;
        }

        /// <summary>White pixel-font text (tinted by USS), cached.</summary>
        public static Texture2D Text(string s)
        {
            if (textCache.TryGetValue(s, out var t) && t) return t;
            t = PixelFont.Render(new[] { s }, 1, v => Color.Lerp(Color.white, new Color(0.8f, 0.78f, 0.86f), v), new Color(0.08f, 0.03f, 0.1f));
            if (textCache.Count > 256) textCache.Clear();
            textCache[s] = t;
            return t;
        }
    }

    /// <summary>The options page, shared by the title menu and the pause menu. Every change applies and saves at once.</summary>
    public static class OptionsPage
    {
        public static MenuPage Build(Action back)
        {
            var p = new MenuPage("OPTIONS");
            p.Add(new MenuItem("MASTER VOLUME") { Adjust = d => Step(ref GameSettings.Master, d), Slider = () => GameSettings.Master, SetValue = v => { GameSettings.Master = v; Changed(); } });
            p.Add(new MenuItem("MUSIC") { Adjust = d => Step(ref GameSettings.MusicVolume, d), Slider = () => GameSettings.MusicVolume, SetValue = v => { GameSettings.MusicVolume = v; Changed(); } });
            p.Add(new MenuItem("EFFECTS") { Adjust = d => Step(ref GameSettings.EffectsVolume, d), Slider = () => GameSettings.EffectsVolume, SetValue = v => { GameSettings.EffectsVolume = v; Changed(); } });
            p.Add(new MenuItem("SCREEN SHAKE")
            {
                Adjust = d => { GameSettings.Shake = Cycle(GameSettings.Shake, d, 3); Changed(); },
                Value = () => GameSettings.LevelNames[GameSettings.Shake],
            });
            p.Add(new MenuItem("FLASHING LIGHTS")
            {
                Adjust = d => { GameSettings.Flashing = Cycle(GameSettings.Flashing, d, 3); Changed(); },
                Value = () => GameSettings.LevelNames[GameSettings.Flashing],
            });
            p.Add(new MenuItem("FULLSCREEN")
            {
                Adjust = _ => GameSettings.SetFullscreen(!GameSettings.Fullscreen),
                Value = () => GameSettings.Fullscreen ? "ON" : "OFF",
                Enabled = () => !Application.isEditor && Application.platform != RuntimePlatform.WebGLPlayer,
            });
            p.Add(new MenuItem("RESOLUTION")
            {
                Adjust = d =>
                {
                    var list = GameSettings.Resolutions();
                    GameSettings.SetResolution(list[Cycle(GameSettings.CurrentResolutionIndex(list), d, list.Count)]);
                },
                Value = () => $"{Screen.width}X{Screen.height}",
                Enabled = () => !Application.isEditor && Application.platform != RuntimePlatform.WebGLPlayer && !GameSettings.Fullscreen,
            });
            p.Add(new MenuItem("VSYNC")
            {
                Adjust = _ => { GameSettings.VSync = !GameSettings.VSync; Changed(); },
                Value = () => GameSettings.VSync ? "ON" : "OFF",
            });
            p.Add("BACK", back);
            p.Back = back;
            return p;
        }

        static void Step(ref float v, int d)
        {
            v = Mathf.Clamp01(Mathf.Round(v * 10f + d) / 10f);
            Changed();
        }

        static int Cycle(int v, int d, int n) => ((v + d) % n + n) % n;

        static void Changed() { GameSettings.Apply(); GameSettings.Save(); }
    }
}
