using DeskNest.App;
using DeskNest.Core;
using DeskNest.Platform;
using Godot;

namespace DeskNest.Studio;

/// <summary>The management window: tabs for buddies, wardrobe, capsule machine, crafting, collection and settings.</summary>
public sealed partial class StudioWindow : Window
{
    public static readonly string[] TabIds = ["buddies", "dressup", "capsule", "craft", "inventory", "collection", "personality", "visits", "settings"];

    private readonly GameApp _app;
    private readonly Dictionary<string, TabView> _views = [];
    private readonly Dictionary<string, Button> _tabButtons = [];
    private readonly Dictionary<string, Label> _chips = [];
    private readonly Dictionary<string, (Label Label, string Key)> _chipNames = [];
    private readonly VBoxContainer _content;
    private readonly ScrollContainer _scroll;
    private readonly VBoxContainer _toasts;
    private readonly Button _gift;
    private string _current = "buddies";
    private int _revision = -1;
    private int _locale = -1;

    public string CurrentTab => _current;

    /// <summary>The page on screen, for recordings that point at its buttons.</summary>
    public Control? CurrentView => _content.GetChildren().OfType<Control>().FirstOrDefault();

    public StudioWindow(GameApp app)
    {
        _app = app;
        Title = GameApp.ProductName + " Studio";
        // Design pixels at 100 %, larger on high-density monitors, never larger than the desktop.
        int screen = DisplayServer.GetPrimaryScreen();
        float ui = Ui.Scale(screen);
        Ui.ScaleContent(this, screen);
        var area = DisplayServer.ScreenGetUsableRect(screen);
        Size = new Vector2I((int)MathF.Min(1220 * ui, area.Size.X - 40), (int)MathF.Min(840 * ui, area.Size.Y - 40));
        MinSize = new Vector2I((int)MathF.Min(1000 * ui, Size.X), (int)MathF.Min(660 * ui, Size.Y));
        if (app.InTrailer)
        {
            // Recordings show the studio as a window floating over their stage.
            var rect = Trailer.TrailerDirector.StudioRect;
            Size = new Vector2I((int)rect.Size.X, (int)rect.Size.Y);
            MinSize = Vector2I.Zero;
            Position = new Vector2I((int)rect.Position.X, (int)rect.Position.Y);
        }
        Theme = Ui.Theme;
        Visible = false;
        // A real window of its own. The desktop overlay is click-through everywhere except on the
        // characters, so a studio embedded in it could never be clicked or take keyboard focus.
        // Trailer recordings are the exception: they capture the root viewport, so there it stays inside it.
        ForceNative = !app.InTrailer;
        CloseRequested += () => Hide();
        _gift = Ui.PrimaryButton("");
        _gift.Pressed += () =>
        {
            if (State.ClaimDailyGift())
            {
                App.Sfx.Play(Sfx.Kind.LevelUp);
                ShowToast(T("toast.dailyGift"));
            }
        };

        // The window itself is transparent (the desktop overlays need that), so the studio paints its own backdrop.
        AddChild(new Panel { AnchorRight = 1f, AnchorBottom = 1f, Theme = Ui.Theme });

        var root = new VBoxContainer { AnchorRight = 1f, AnchorBottom = 1f };
        root.AddChild(BuildTopBar());
        root.AddChild(BuildTabBar());
        root.AddChild(new HSeparator());

        var scroll = _scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 14);
        margin.AddThemeConstantOverride("margin_bottom", 24);
        _content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        margin.AddChild(_content);
        scroll.AddChild(margin);
        root.AddChild(scroll);
        AddChild(root);

        _toasts = new VBoxContainer
        {
            AnchorLeft = 0.5f, AnchorTop = 1f, AnchorRight = 0.5f, AnchorBottom = 1f,
            GrowHorizontal = Control.GrowDirection.Both, GrowVertical = Control.GrowDirection.Begin,
            OffsetBottom = -28, Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _toasts.AddThemeConstantOverride("separation", 8);
        AddChild(_toasts);

        app.AddChild(this);
        CenterOnPrimary();
    }

    private GameApp App => _app;
    private GameState State => _app.State;
    private string T(string key) => State.I18n.T(key);
    private string T(string key, params (string, object?)[] args) => State.I18n.T(key, args);

    private void CenterOnPrimary()
    {
        var area = DisplayServer.ScreenGetUsableRect(DisplayServer.GetPrimaryScreen());
        Position = area.Position + (area.Size - Size) / 2;
    }

    // ---- chrome -------------------------------------------------------------------------

    private Control BuildTopBar()
    {
        var bar = new PanelContainer();
        var bg = Ui.StyleFlat(Ui.Bg, 0);
        bg.ContentMarginLeft = 18; bg.ContentMarginRight = 18; bg.ContentMarginTop = 10; bg.ContentMarginBottom = 10;
        bar.AddThemeStyleboxOverride("panel", bg);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        var title = Ui.Heading("DeskNest Studio", 20);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(title);
        if (GameApp.IsDemo)
        {
            var badge = new Label { Text = "DEMO", TooltipText = T("demo.badgeTip"), MouseFilter = Control.MouseFilterEnum.Pass };
            badge.AddThemeFontSizeOverride("font_size", 13);
            badge.AddThemeColorOverride("font_color", Ui.InkStrong);
            var pill = new PanelContainer { TooltipText = T("demo.badgeTip"), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            pill.AddThemeStyleboxOverride("panel", Ui.StyleFlat(Ui.Accent, 10));
            var pad = new MarginContainer();
            pad.AddThemeConstantOverride("margin_left", 10);
            pad.AddThemeConstantOverride("margin_right", 10);
            pad.AddThemeConstantOverride("margin_top", 2);
            pad.AddThemeConstantOverride("margin_bottom", 2);
            pad.AddChild(badge);
            pill.AddChild(pad);
            row.AddChild(pill);
        }

        row.AddChild(Chip("coins", Ui.Gold, () => State.Data.Currencies.Coins.ToString("N0")));
        row.AddChild(Chip("gems", Ui.Primary, () => State.Data.Currencies.Gems.ToString()));
        row.AddChild(Chip("skill", Ui.Success, () => State.Data.Currencies.SkillPoints.ToString()));
        row.AddChild(Chip("shards", new Color("#8fb7d8"), () => State.Data.Currencies.Shards.ToString()));
        row.AddChild(Chip("treats", Ui.Accent, () => State.Data.Currencies.Treats.ToString()));
        row.AddChild(_gift);
        bar.AddChild(row);
        return bar;
    }

    private Control Chip(string id, Color dot, Func<string> value)
    {
        string key = "currency." + (id == "skill" ? "skillPoints" : id);
        var box = new PanelContainer { TooltipText = T(key) };
        box.AddThemeStyleboxOverride("panel", Ui.Chip(Ui.Panel));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var swatch = new Panel { CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        swatch.AddThemeStyleboxOverride("panel", Ui.StyleFlat(dot, 6));
        var name = new Label { Text = T(key) };
        name.AddThemeFontSizeOverride("font_size", 13);
        name.AddThemeColorOverride("font_color", Ui.InkMuted);
        var label = new Label { Text = value(), CustomMinimumSize = new Vector2(40, 0) };
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", Ui.InkStrong);
        row.AddChild(swatch);
        row.AddChild(name);
        row.AddChild(label);
        box.AddChild(row);
        _chips[id] = label;
        _chipNames[id] = (name, key);
        return box;
    }

    private Control BuildTabBar()
    {
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 4);
        for (int i = 0; i < TabIds.Length; i++)
        {
            string id = TabIds[i];
            var b = new Button { FocusMode = Control.FocusModeEnum.None, ToggleMode = true };
            b.AddThemeStyleboxOverride("normal", TabStyle(new Color("#00000000")));
            b.AddThemeStyleboxOverride("hover", TabStyle(new Color("#ffffff60")));
            b.AddThemeStyleboxOverride("pressed", TabStyle(Ui.Panel));
            b.AddThemeStyleboxOverride("hover_pressed", TabStyle(Ui.Panel));
            b.AddThemeColorOverride("font_color", new Color("#ffffffc4"));
            b.AddThemeColorOverride("font_hover_color", Colors.White);
            b.AddThemeColorOverride("font_pressed_color", Ui.InkStrong);
            b.AddThemeColorOverride("font_hover_pressed_color", Ui.InkStrong);
            b.Pressed += () => Show(id);
            _tabButtons[id] = b;
            bar.AddChild(b);
        }
        var strip = new PanelContainer { Theme = Ui.Theme };
        strip.AddThemeStyleboxOverride("panel", Ui.StyleFlat(Ui.Primary, 0));
        var margin = new MarginContainer { Theme = Ui.Theme };
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddChild(bar);
        strip.AddChild(margin);
        return strip;
    }

    private static StyleBoxFlat TabStyle(Color bg)
    {
        var sb = Ui.StyleFlat(bg, 10);
        sb.ContentMarginLeft = 16; sb.ContentMarginRight = 16; sb.ContentMarginTop = 8; sb.ContentMarginBottom = 8;
        return sb;
    }

    // ---- behaviour ----------------------------------------------------------------------

    private TabView GetView(string id)
    {
        if (!_views.TryGetValue(id, out var view))
        {
            view = id switch
            {
                "buddies" => new BuddiesView(),
                "dressup" => new DressUpView(),
                "capsule" => new CapsuleView(),
                "craft" => new CraftView(),
                "inventory" => new InventoryView(),
                "collection" => new CollectionView(),
                "personality" => new PersonalityView(),
                "visits" => new VisitsView(),
                _ => new SettingsView(),
            };
            _views[id] = view;
        }
        return view;
    }

    public void Show(string tab = "")
    {
        if (!string.IsNullOrEmpty(tab) && Array.IndexOf(TabIds, tab) >= 0) _current = tab;
        Visible = true;
        Rebuild();
        WindowChrome.BringToFront(WindowChrome.HandleOf(this));
    }

    private void Rebuild()
    {
        var tr = State.I18n;
        foreach (var (id, b) in _tabButtons)
        {
            b.Text = tr.T("tab." + id);
            b.SetPressedNoSignal(id == _current);
        }
        _gift.Text = tr.T("gift.claim");
        _gift.Visible = State.CanClaimDailyGift;

        // Views are kept alive across rebuilds (a view may hold scroll position or an animation);
        // only the attached one is swapped out.
        foreach (var c in _content.GetChildren().ToList()) _content.RemoveChild(c);
        var view = GetView(_current);
        try
        {
            view.Build();
        }
        catch (Exception e)
        {
            GD.PushWarning($"Tab '{_current}' failed to build: {e}");
            view.AddChild(new Label { Text = $"This page failed to build: {e.Message}" });
        }
        _content.AddChild(view);
        _revision = State.Revision;
        _locale = (int)State.Data.Settings.Locale;
        UpdateChipNames();
        UpdateChips();
    }

    /// <summary>Called a few times per second: refresh counters and rebuild the page when state changed.</summary>
    public void TickLight()
    {
        if (!Visible) return;
        UpdateChips();
        _gift.Visible = State.CanClaimDailyGift;
        GetView(_current).RefreshLight();
        // Never rebuild while the player is typing or holding a slider: it would steal the caret
        // or replace the control under the pointer.
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        if (Input.IsMouseButtonPressed(MouseButton.Left)) return;
        if (State.Revision != _revision || (int)State.Data.Settings.Locale != _locale) Rebuild();
    }

    private void UpdateChips()
    {
        var c = State.Data.Currencies;
        _chips["coins"].Text = c.Coins.ToString("N0");
        _chips["gems"].Text = c.Gems.ToString();
        _chips["skill"].Text = c.SkillPoints.ToString();
        _chips["shards"].Text = c.Shards.ToString();
        _chips["treats"].Text = c.Treats.ToString();
    }

    /// <summary>Chip captions follow the UI language; they are rebuilt with the rest of the chrome.</summary>
    private void UpdateChipNames()
    {
        foreach (var (id, (label, key)) in _chipNames) label.Text = State.I18n.T(key);
    }

    /// <summary>Locale, font size or theme changed: drop every page so it is built from scratch.</summary>
    public void RebuildAll()
    {
        foreach (var c in _content.GetChildren().ToList()) _content.RemoveChild(c);
        foreach (var v in _views.Values) v.QueueFree();
        _views.Clear();
        _revision = -1;
        Rebuild();
    }

    /// <summary>Prints the geometry of the main regions; used by <c>--debug-layout</c> to chase layout bugs.</summary>
    /// <summary>Checks the current page for controls that stick out past the content area; used by <c>--debug-layout</c>.</summary>
    public void DumpLayout()
    {
        float limit = _scroll.GetGlobalRect().End.X - 18 + 1f; // the page's right margin included
        var over = new List<string>();
        void Walk(Node node, int depth)
        {
            if (node is Control c)
            {
                var rect = c.GetGlobalRect();
                if (depth <= 3)
                    GD.Print($"{new string(' ', depth * 2)}{c.GetType().Name} '{c.Name}' rect={rect} min={c.GetCombinedMinimumSize()} flagsH={c.SizeFlagsHorizontal} flagsV={c.SizeFlagsVertical}");
                if (rect.Size.X > 0 && rect.End.X > limit) over.Add($"{c.GetType().Name} '{c.Name}' rect={rect}");
            }
            foreach (var child in node.GetChildren()) Walk(child, depth + 1);
        }
        Walk(_content, 0);
        GD.Print($"page minimum size {_content.GetCombinedMinimumSize()} in a viewport {_scroll.Size}");
        // One-line labels wider than this are what make the window grow; list them so they can be turned into Hint().
        var longLabels = new List<(float Width, string Info)>();
        void Collect(Node node)
        {
            if (node is Label label && label.Visible && label.AutowrapMode == TextServer.AutowrapMode.Off)
            {
                float width = label.GetThemeFont("font").GetStringSize(label.Text, HorizontalAlignment.Left, -1, label.GetThemeFontSize("font_size")).X;
                if (width > 300) longLabels.Add((width, $"{width:0} px  '{label.Text}'"));
            }
            foreach (var child in node.GetChildren()) Collect(child);
        }
        Collect(_content);
        foreach (var item in longLabels.OrderByDescending(x => x.Width).Take(6)) GD.Print("  long label: " + item.Info);
        GD.Print(over.Count == 0 ? "LAYOUT OK: nothing extends past the page" : $"LAYOUT OVERFLOW: {over.Count} control(s) extend past x={limit}");
        foreach (var line in over.Take(12)) GD.Print("  " + line);
    }

    public void ShowToast(string text)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.Theme };
        panel.AddThemeStyleboxOverride("panel", Ui.Card(dark: true, radius: 12));
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 14);
        label.AddThemeColorOverride("font_color", Colors.White);
        panel.AddChild(label);
        panel.Modulate = new Color(1, 1, 1, 0);
        _toasts.AddChild(panel);
        var tween = panel.CreateTween();
        tween.TweenProperty(panel, "modulate:a", 1f, 0.18);
        tween.TweenInterval(2.8);
        tween.TweenProperty(panel, "modulate:a", 0f, 0.4);
        tween.TweenCallback(Callable.From(panel.QueueFree));
    }
}
