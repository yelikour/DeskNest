using Godot;

namespace DeskNest.App;

/// <summary>Colours and the shared control theme. Built in code so there is no binary theme resource to keep in sync.</summary>
public static class Ui
{
    // ---- palette -------------------------------------------------------------
    public static readonly Color Bg = new("#f6f3ff");
    public static readonly Color Panel = new("#ffffff");
    public static readonly Color PanelAlt = new("#efe9ff");
    public static readonly Color Line = new("#ddd4f5");
    public static readonly Color Ink = new("#3a3352");
    public static readonly Color InkMuted = new("#7a7390");
    public static readonly Color InkStrong = new("#241f38");
    public static readonly Color Primary = new("#7c6cf0");
    public static readonly Color PrimaryHover = new("#8f82f5");
    public static readonly Color PrimaryPressed = new("#695ad9");
    public static readonly Color OnPrimary = new("#ffffff");
    public static readonly Color Accent = new("#ffb35c");
    public static readonly Color Success = new("#5fc08b");
    public static readonly Color Danger = new("#ee6b6e");
    public static readonly Color Gold = new("#ffc247");

    public static Color Rarity(DeskNest.Core.Rarity r) => r switch
    {
        DeskNest.Core.Rarity.N => new Color("#9aa3ad"),
        DeskNest.Core.Rarity.R => new Color("#6fa8ef"),
        DeskNest.Core.Rarity.S => new Color("#b982f0"),
        _ => new Color("#ffc247"),
    };

    public static Color RarityBg(DeskNest.Core.Rarity r) => Rarity(r).Lightened(0.72f);

    // ---- font ----------------------------------------------------------------
    private static Font? _font;
    public static int BaseFontSize { get; private set; } = 15;

    public static Font Font
    {
        get
        {
            if (_font != null) return _font;
            _font = ResourceLoader.Exists("res://assets/ui/system_font.tres")
                ? ResourceLoader.Load<Font>("res://assets/ui/system_font.tres")
                : null;
            _font ??= ThemeDB.FallbackFont;
            return _font;
        }
    }

    // ---- HiDPI -----------------------------------------------------------------
    /// <summary>Replaces the monitor's scale for tests and trailer recordings; null asks the display server.</summary>
    public static float? ScaleOverride { get; set; }

    /// <summary>
    /// Device pixels per design pixel. Godot reports a monitor's scale but scales nothing on its own,
    /// so every window asks for it once. DESKNEST_UI_SCALE=1.5 previews a high-density screen.
    /// </summary>
    public static float Scale(int screen) =>
        ScaleOverride ?? Math.Clamp(DisplayServer.ScreenGetScale(screen), 0.5f, 4f);

    /// <summary>Lay a window out in design pixels and let Godot scale it to the monitor's density.</summary>
    public static void ScaleContent(Window window, int screen)
    {
        float scale = Scale(screen);
        window.ContentScaleSize = Vector2I.Zero;
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
        window.ContentScaleFactor = scale;
        // At 100 % nothing changes: the mode stays off, so the everyday path is the one that is tested.
        window.ContentScaleMode = scale > 1f ? Window.ContentScaleModeEnum.CanvasItems : Window.ContentScaleModeEnum.Disabled;
    }

    // ---- theme ---------------------------------------------------------------
    private static Theme? _theme;

    /// <summary>size 0 small, 1 medium, 2 large.</summary>
    public static int FontScale
    {
        get => BaseFontSize switch { 14 => 0, 16 => 2, _ => 1 };
        set
        {
            int size = value switch { 0 => 14, 2 => 16, _ => 15 };
            if (size == BaseFontSize) return;
            BaseFontSize = size;
            _theme = null;
        }
    }

    public static Theme Theme => _theme ??= Build();

    private static StyleBoxFlat Flat(Color bg, int radius, Color? border = null, int borderWidth = 0, float alpha = 1f)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg with { A = bg.A * alpha },
            CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
            BorderWidthLeft = borderWidth, BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth, BorderWidthBottom = borderWidth,
            BorderColor = border ?? bg,
        };
        return sb;
    }

    /// <summary>A rounded rectangle, optionally outlined.</summary>
    public static StyleBoxFlat StyleFlat(Color bg, int radius, Color? border = null, int borderWidth = 0) =>
        Flat(bg, radius, border, borderWidth);

    private static StyleBoxFlat Pad(StyleBoxFlat sb, float l, float t, float r, float b)
    {
        sb.ContentMarginLeft = l; sb.ContentMarginTop = t; sb.ContentMarginRight = r; sb.ContentMarginBottom = b;
        return sb;
    }

    /// <summary>A rounded white card with a soft drop shadow.</summary>
    public static StyleBoxFlat Card(bool dark = false, int radius = 16)
    {
        var sb = Flat(dark ? new Color("#2e2846") : Panel, radius, dark ? new Color("#4a4070") : Line, 1);
        sb.ShadowColor = new Color(0.25f, 0.18f, 0.45f, dark ? 0.3f : 0.12f);
        sb.ShadowSize = 10;
        sb.ShadowOffset = new Vector2(0, 4);
        return sb;
    }

    public static StyleBoxFlat Chip(Color bg) => Pad(Flat(bg, 10), 10, 4, 10, 4);

    private static Theme Build()
    {
        var t = new Theme { DefaultFont = Font, DefaultFontSize = BaseFontSize };

        // Buttons
        var normal = Pad(Flat(PanelAlt, 10, Line, 1), 14, 7, 14, 7);
        var hover = Pad(Flat(new Color("#e6ddff"), 10, Primary, 1), 14, 7, 14, 7);
        var pressed = Pad(Flat(new Color("#d7cbff"), 10, PrimaryPressed, 1), 14, 7, 14, 7);
        var disabled = Pad(Flat(new Color("#f1eef8"), 10, Line, 1), 14, 7, 14, 7);
        var focus = Pad(Flat(new Color(Primary, 0.25f), 10, Primary, 2), 14, 7, 14, 7);
        t.SetStylebox("normal", "Button", normal);
        t.SetStylebox("hover", "Button", hover);
        t.SetStylebox("pressed", "Button", pressed);
        t.SetStylebox("disabled", "Button", disabled);
        t.SetStylebox("focus", "Button", focus);
        t.SetColor("font_color", "Button", Ink);
        t.SetColor("font_hover_color", "Button", InkStrong);
        t.SetColor("font_pressed_color", "Button", InkStrong);
        t.SetColor("font_disabled_color", "Button", InkMuted with { A = 0.6f });
        t.SetColor("icon_normal_color", "Button", Ink);

        // Panels
        t.SetStylebox("panel", "Panel", Flat(Bg, 0));
        t.SetStylebox("panel", "PanelContainer", Pad(Card(), 14, 12, 14, 12));
        t.SetStylebox("panel", "ScrollContainer", Flat(Panel, 0));

        // Labels
        t.SetColor("font_color", "Label", Ink);

        // Line edits
        var le = Pad(Flat(Panel, 8, Line, 1), 10, 6, 10, 6);
        t.SetStylebox("normal", "LineEdit", le);
        t.SetStylebox("focus", "LineEdit", Pad(Flat(Panel, 8, Primary, 2), 10, 6, 10, 6));
        t.SetStylebox("read_only", "LineEdit", Pad(Flat(PanelAlt, 8, Line, 1), 10, 6, 10, 6));
        t.SetColor("font_color", "LineEdit", InkStrong);
        t.SetColor("caret_color", "LineEdit", Primary);
        t.SetColor("selection_color", "LineEdit", new Color(Primary, 0.3f));

        // Option buttons
        t.SetStylebox("normal", "OptionButton", normal);
        t.SetStylebox("hover", "OptionButton", hover);
        t.SetStylebox("pressed", "OptionButton", pressed);
        t.SetStylebox("focus", "OptionButton", focus);
        t.SetColor("font_color", "OptionButton", Ink);
        t.SetColor("font_hover_color", "OptionButton", InkStrong);
        t.SetColor("font_pressed_color", "OptionButton", InkStrong);

        // Check boxes
        t.SetColor("font_color", "CheckBox", Ink);
        t.SetColor("font_hover_color", "CheckBox", InkStrong);
        t.SetColor("font_pressed_color", "CheckBox", InkStrong);
        t.SetColor("font_hover_pressed_color", "CheckBox", InkStrong);
        t.SetColor("font_focus_color", "CheckBox", Ink);

        // Progress bars
        t.SetStylebox("background", "ProgressBar", Flat(PanelAlt, 6));
        t.SetStylebox("fill", "ProgressBar", Flat(Primary, 6));
        t.SetColor("font_color", "ProgressBar", InkStrong);

        // Tabs
        t.SetStylebox("tab_unselected", "TabContainer", Pad(Flat(new Color("#00000000"), 10), 14, 6, 14, 6));
        t.SetStylebox("tab_hovered", "TabContainer", Pad(Flat(new Color("#ffffff5a"), 10), 14, 6, 14, 6));
        t.SetStylebox("tab_selected", "TabContainer", Pad(Flat(Panel, 10), 14, 6, 14, 6));
        t.SetStylebox("tabbar_background", "TabContainer", Flat(new Color("#00000000"), 0));
        t.SetStylebox("panel", "TabContainer", Flat(new Color("#00000000"), 0));
        t.SetColor("font_selected_color", "TabContainer", InkStrong);
        t.SetColor("font_unselected_color", "TabContainer", new Color("#ffffffb0"));
        t.SetColor("font_hovered_color", "TabContainer", Colors.White);
        t.SetColor("font_hovered_selected_color", "TabContainer", InkStrong);
        t.SetConstant("separation", "TabContainer", 4);

        // Item lists
        t.SetStylebox("panel", "ItemList", Flat(new Color("#00000000"), 0));
        t.SetStylebox("selected", "ItemList", Flat(new Color(Primary, 0.22f), 8));
        t.SetStylebox("selected_focus", "ItemList", Flat(new Color(Primary, 0.3f), 8));
        t.SetStylebox("hovered", "ItemList", Flat(new Color(Primary, 0.12f), 8));
        t.SetStylebox("cursor", "ItemList", Flat(Primary, 2));
        t.SetStylebox("cursor_unfocused", "ItemList", Flat(new Color(Primary, 0.5f), 2));
        t.SetColor("font_color", "ItemList", Ink);
        t.SetColor("font_selected_color", "ItemList", InkStrong);
        t.SetColor("font_hovered_color", "ItemList", InkStrong);

        // Menus
        t.SetStylebox("panel", "PopupMenu", Card());
        t.SetStylebox("hover", "PopupMenu", Flat(new Color(Primary, 0.18f), 8));
        t.SetColor("font_color", "PopupMenu", Ink);
        t.SetColor("font_hover_color", "PopupMenu", InkStrong);
        t.SetColor("font_disabled_color", "PopupMenu", InkMuted);
        t.SetConstant("v_separation", "PopupMenu", 8);

        // Scrollbars: a thin rounded track and grabber, no arrow buttons.
        ImageTexture empty = Empty();
        foreach (string bar in new[] { "VScrollBar", "HScrollBar" })
        {
            var track = Flat(new Color(PanelAlt, 0.7f), 5);
            t.SetConstant("scrollbar_width", bar, 10);
            t.SetStylebox("scroll", bar, track);
            t.SetStylebox("scroll_focus", bar, track);
            t.SetStylebox("grabber", bar, Flat(new Color("#c9bdf5"), 5));
            t.SetStylebox("grabber_highlight", bar, Flat(Primary, 5));
            t.SetStylebox("grabber_pressed", bar, Flat(PrimaryPressed, 5));
            t.SetStylebox("grabber_area", bar, Flat(PanelAlt, 5));
            t.SetStylebox("grabber_area_highlight", bar, Flat(PanelAlt, 5));
            foreach (string arrow in new[] { "increment", "increment_highlight", "increment_pressed", "decrement", "decrement_highlight", "decrement_pressed" })
                t.SetIcon(arrow, bar, empty);
        }

        // Sliders. The track is only as thick as the stylebox's content margins, so they are set explicitly.
        foreach (string slider in new[] { "HSlider", "VSlider" })
        {
            t.SetStylebox("slider", slider, Pad(Flat(PanelAlt, 6), 2, 4, 2, 4));
            t.SetStylebox("grabber_area", slider, Pad(Flat(Primary, 6), 2, 4, 2, 4));
            t.SetStylebox("grabber_area_highlight", slider, Pad(Flat(PrimaryHover, 6), 2, 4, 2, 4));
            t.SetIcon("grabber", slider, Circle(18, Primary));
            t.SetIcon("grabber_highlight", slider, Circle(20, PrimaryHover));
            t.SetIcon("grabber_disabled", slider, Circle(18, Line));
            t.SetIcon("tick", slider, empty);
            t.SetIcon("tick_disabled", slider, empty);
            t.SetConstant("center_grabber", slider, 1);
        }

        // Switches
        t.SetIcon("checked", "CheckButton", Pill(true));
        t.SetIcon("unchecked", "CheckButton", Pill(false));
        t.SetIcon("checked_mirrored", "CheckButton", Pill(true));
        t.SetIcon("unchecked_mirrored", "CheckButton", Pill(false));
        t.SetIcon("checked_disabled", "CheckButton", Pill(true, true));
        t.SetIcon("unchecked_disabled", "CheckButton", Pill(false, true));
        t.SetColor("font_color", "CheckButton", Ink);
        t.SetColor("font_hover_color", "CheckButton", InkStrong);
        t.SetColor("font_pressed_color", "CheckButton", InkStrong);
        t.SetColor("font_hover_pressed_color", "CheckButton", InkStrong);
        t.SetColor("font_focus_color", "CheckButton", Ink);
        t.SetColor("font_disabled_color", "CheckButton", InkMuted with { A = 0.6f });

        // Misc
        t.SetStylebox("separator", "HSeparator", Pad(Flat(Line, 0), 0, 1, 0, 1));
        t.SetStylebox("separator", "VSeparator", Pad(Flat(Line, 0), 1, 0, 1, 0));
        t.SetStylebox("panel", "TooltipPanel", Flat(InkStrong, 8));
        t.SetColor("font_color", "TooltipLabel", Colors.White);
        t.SetStylebox("panel", "Tree", Flat(new Color("#00000000"), 0));
        t.SetColor("font_color", "Tree", Ink);
        t.SetConstant("outline_size", "Button", 0);
        return t;
    }

    private static ImageTexture Empty() => ImageTexture.CreateFromImage(Image.CreateEmpty(1, 1, false, Image.Format.Rgba8));

    /// <summary>A round knob with a pale rim, drawn rather than shipped so the theme stays one file.</summary>
    private static ImageTexture Circle(int size, Color colour)
    {
        var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        float r = size / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + 0.5f - r, y + 0.5f - r).Length();
                float alpha = Mathf.Clamp(r - d, 0f, 1f);
                if (alpha <= 0) continue;
                Color c = d > r - 2.2f ? new Color(1, 1, 1, alpha) : new Color(colour, alpha);
                img.SetPixel(x, y, c);
            }
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>An on/off pill switch in the palette colours.</summary>
    private static ImageTexture Pill(bool on, bool disabled = false)
    {
        const int w = 34, h = 18;
        float r = h / 2f - 1f;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        Color track = on ? Primary : new Color("#cfc4ef");
        if (disabled) track = track with { A = 0.4f };
        var knobCentre = new Vector2(on ? w - r - 1.5f : r + 1.5f, h / 2f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                // Signed distance to a pill that spans the image with a one-pixel margin.
                var rel = new Vector2(Mathf.Max(Mathf.Abs(p.X - w / 2f) - (w / 2f - 1f - r), 0f), Mathf.Abs(p.Y - h / 2f));
                float alpha = Mathf.Clamp(0.5f - (rel.Length() - r), 0f, 1f);
                if (alpha <= 0) continue;
                img.SetPixel(x, y, new Color(track, alpha));
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = new Vector2(x + 0.5f, y + 0.5f).DistanceTo(knobCentre);
                float alpha = Mathf.Clamp(r - 1.5f + 0.5f - d, 0f, 1f);
                if (alpha <= 0) continue;
                img.SetPixel(x, y, new Color(Colors.White, alpha * (disabled ? 0.6f : 1f)));
            }
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Make a primary call-to-action button.</summary>
    public static Button PrimaryButton(string text)
    {
        var b = new Button { Text = text };
        b.AddThemeStyleboxOverride("normal", Pad(Flat(Primary, 10), 16, 8, 16, 8));
        b.AddThemeStyleboxOverride("hover", Pad(Flat(PrimaryHover, 10), 16, 8, 16, 8));
        b.AddThemeStyleboxOverride("pressed", Pad(Flat(PrimaryPressed, 10), 16, 8, 16, 8));
        b.AddThemeStyleboxOverride("focus", Pad(Flat(Primary, 10), 16, 8, 16, 8));
        b.AddThemeStyleboxOverride("disabled", Pad(Flat(Primary with { A = 0.4f }, 10), 16, 8, 16, 8));
        b.AddThemeColorOverride("font_color", OnPrimary);
        b.AddThemeColorOverride("font_hover_color", OnPrimary);
        b.AddThemeColorOverride("font_pressed_color", OnPrimary);
        b.AddThemeColorOverride("font_disabled_color", OnPrimary with { A = 0.7f });
        return b;
    }

    public static Label Heading(string text, int size = 20)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", InkStrong);
        return l;
    }

    public static Label Muted(string text)
    {
        var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        l.AddThemeColorOverride("font_color", InkMuted);
        return l;
    }
}
