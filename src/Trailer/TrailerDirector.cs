using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Trailer;

/// <summary>
/// Scripts a short, fully repeatable play-through for the store trailer: a painted desktop, a pointer
/// that pats the buddy, switches modes and drives the studio, captions in the chosen language.
/// Started with <c>--trailer=&lt;locale&gt;</c>; tools/trailer.py records it with Godot's movie maker.
/// </summary>
public sealed partial class TrailerDirector : Node
{
    /// <summary>Seconds of picture; the recorder captures exactly this many frames.</summary>
    public const double Length = 56;
    public const int StageWidth = 1920, StageHeight = 1080;
    public const float Taskbar = 64f;
    /// <summary>The studio floats over the desktop as a window of this size, centred.</summary>
    public static readonly Rect2 StudioRect = new(new Vector2((StageWidth - 1440) / 2, 60), new Vector2(1440, 860));

    private readonly record struct Cue(double At, Action Run);

    private readonly GameApp _app;
    private readonly TrailerDesk _desk = new();
    private readonly List<Cue> _cues = [];
    private readonly List<(double From, double To, string Key)> _captions = [];
    private readonly Label _caption;
    private readonly TrailerPointer _pointer = new();
    // The pointer's home. Embedded windows are drawn above every canvas layer of the stage, so while
    // the studio is up this layer moves into the studio's own window, above its pages.
    private readonly CanvasLayer _pointerLayer = new() { Layer = 1000 };
    // Which studio button the pointer is heading for; re-read every frame because pages are rebuilt
    // and relaid out under it, which moves the button after the glide started.
    private (Func<string> Text, double Duration)? _aim;
    private Vector2? _pending;
    private readonly ColorRect _fade = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Control _outro;
    private readonly double _outroAt = Length - 5.5;
    private double _time;
    private int _next;
    private bool _done;

    /// <summary>Off for stills: store screenshots show the game, captions belong to the film.</summary>
    public bool ShowCaptions { get; set; } = true;
    private readonly List<(double At, string Path)> _captures = [];
    private double _lastCapture = -1;

    /// <summary>Stills to take during the run; see tools/trailer.py. They fire in time order, whatever order they were asked in.</summary>
    public void CaptureAt(double seconds, string path)
    {
        _captures.Add((seconds, path));
        _captures.Sort((a, b) => a.At.CompareTo(b.At));
    }

    public TrailerDirector(GameApp app)
    {
        _app = app;

        var stage = new CanvasLayer { Layer = -10 };
        _desk.AnchorRight = 1f;
        _desk.AnchorBottom = 1f;
        _desk.MouseFilter = Control.MouseFilterEnum.Ignore;
        stage.AddChild(_desk);
        AddChild(stage);

        var ui = new CanvasLayer { Layer = 100 };
        _caption = new Label
        {
            Theme = Ui.Theme,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _caption.AddThemeFontSizeOverride("font_size", 38);
        _caption.AddThemeColorOverride("font_color", Colors.White);
        _caption.AddThemeColorOverride("font_outline_color", new Color(0.16f, 0.11f, 0.3f, 0.9f));
        _caption.AddThemeConstantOverride("outline_size", 14);
        ui.AddChild(_caption);
        CaptionUnderWindow(false);
        _pointerLayer.AddChild(_pointer);
        AddChild(_pointerLayer);
        _outro = BuildOutro();
        ui.AddChild(_outro);
        // Over everything in this layer, captions and title card included; dark on the very first frame.
        _fade.AnchorRight = 1f;
        _fade.AnchorBottom = 1f;
        _fade.Color = new Color(0.05f, 0.03f, 0.1f, 1f);
        ui.AddChild(_fade);
        AddChild(ui);

        Plan();
        _cues.Sort((a, b) => a.At.CompareTo(b.At));
    }

    public override void _Process(double delta)
    {
        _time += delta;
        while (_next < _cues.Count && _cues[_next].At <= _time) _cues[_next++].Run();

        // The studio's pages are laid out in its window, and the engine may move that window when it shows it.
        _pointer.Origin = _pointerLayer.GetParent() == _app.Studio ? (Vector2)_app.Studio.Position : Vector2.Zero;
        if (_aim is { } aim && ButtonRect(aim.Text()) is { } live && live != _pointer.Target)
        {
            // A page that is rebuilt under the pointer hands out a fresh button; trust its place only
            // once it is laid out, i.e. on screen, and the same two frames running.
            if (live != _pending) _pending = live;
            else _pointer.GlideTo(live, aim.Duration, _time - aim.Duration, from: _pointer.Position + _pointer.Origin);
        }
        _pointer.Step(_time);
        if (_time >= _outroAt)
        {
            if (!_outro.Visible)
            {
                ((Label)_outro.FindChild("Tagline", true, false)).Text = _app.State.I18n.T("trailer.c9");
                _outro.Visible = true;
                _caption.Text = "";
                _pointer.Visible = false;
                if (_app.MainOverlay is { } overlay) overlay.UiHidden = true;
            }
            _outro.Modulate = new Color(1, 1, 1, Mathf.Clamp((float)((_time - _outroAt) / 0.8), 0, 1));
        }
        else
        {
            var cap = _captions.Find(c => _time >= c.From && _time < c.To);
            _caption.Text = ShowCaptions && cap.Key != null ? _app.State.I18n.T(cap.Key) : "";
        }
        _fade.Color = new Color(0.05f, 0.03f, 0.1f, FadeAlpha());

        // --capture=<seconds>|<path>: stills for the store page, taken at exact moments of the run.
        while (_captures.Count > 0 && _time >= _captures[0].At)
        {
            var (at, path) = _captures[0];
            _captures.RemoveAt(0);
            try
            {
                _app.GetViewport().GetTexture().GetImage().SavePng(path);
                GD.Print($"trailer still at {at:0.0}s saved to {path}");
            }
            catch (Exception e) { GD.PushWarning($"trailer still failed: {e.Message}"); }
            _lastCapture = _time;
        }
        if (!_done && _captures.Count == 0 && _lastCapture >= 0 && _time >= _lastCapture + 1.0)
        {
            _done = true;
            _app.RequestQuit(); // stills only: no need to play the rest
        }

        if (!_done && _time >= Length)
        {
            _done = true;
            _app.RequestQuit();
        }
    }

    /// <summary>
    /// On the desktop the caption sits in the lower-left third, clear of the buddy, its bubble and toasts;
    /// while the studio window is up it becomes one line in the strip underneath.
    /// </summary>
    private void CaptionUnderWindow(bool underWindow)
    {
        if (underWindow)
        {
            _caption.AnchorLeft = 0f; _caption.AnchorRight = 0f; _caption.AnchorTop = 0f; _caption.AnchorBottom = 0f;
            _caption.OffsetLeft = StudioRect.Position.X + 4; _caption.OffsetRight = StudioRect.End.X - 4;
            _caption.OffsetTop = StudioRect.End.Y + 22; _caption.OffsetBottom = StudioRect.End.Y + 94;
        }
        else
        {
            _caption.AnchorLeft = 0f; _caption.AnchorRight = 0f; _caption.AnchorTop = 1f; _caption.AnchorBottom = 1f;
            _caption.OffsetLeft = 120; _caption.OffsetRight = 820;
            _caption.OffsetTop = -(Taskbar + 250); _caption.OffsetBottom = -(Taskbar + 48);
        }
    }

    private void OpenStudio(string tab)
    {
        _desk.ShadowBehind(StudioRect);
        _app.OpenStudio(tab);
        _pointerLayer.Reparent(_app.Studio, false);
        _pointer.Origin = (Vector2)_app.Studio.Position;
        CaptionUnderWindow(true);
    }

    private void CloseStudio()
    {
        _app.Studio.Hide();
        _pointerLayer.Reparent(this, false);
        _pointer.Origin = Vector2.Zero;
        _aim = null; _pointer.Leave(_time);
        _desk.ShadowBehind(null);
        CaptionUnderWindow(false);
    }

    private float FadeAlpha()
    {
        float fadeIn = 1f - Mathf.Clamp((float)(_time / 1.1), 0, 1);
        float fadeOut = Mathf.Clamp((float)((_time - (Length - 0.9)) / 0.9), 0, 1);
        return MathF.Max(fadeIn, fadeOut);
    }

    // ---- the timeline ----------------------------------------------------------------------

    private void Plan()
    {
        var state = _app.State;
        var tr = state.I18n;
        var overlay = _app.MainOverlay!;
        string T(string key, params (string, object?)[] args) => args.Length == 0 ? tr.T(key) : tr.T(key, args);
        string? Oc() => overlay.PrimaryPet?.Oc?.Id;

        void At(double t, Action run) => _cues.Add(new Cue(t, run));
        void Caption(double from, double to, string key) => _captions.Add((from, to, key));
        void PlayAct(Act a) { if (overlay.PrimaryPet is { } v) v.PlayAct(a); }
        void Emote(string id, double seconds) => overlay.PrimaryPet?.ShowEmote(id, seconds);
        void Say(string pool, double seconds, uint seed)
        {
            if (overlay.PrimaryPet is not { Oc: { } oc } v) return;
            v.Say(tr.Pick(new Rng(seed), oc, pool, state.MoodOf(oc), false) ?? "", seconds);
        }
        void PointTo(Vector2? spot, double seconds)
        {
            _aim = null;
            if (spot is { } p) _pointer.GlideTo(p, seconds, _time);
        }
        void PointToButton(Func<string> text, double seconds)
        {
            _aim = (text, seconds);
            if (ButtonRect(text()) is { } p) _pointer.GlideTo(p, seconds, _time);
        }

        // A wardrobe worth dressing from: everything the demo edition can hand out, plus treats to feed.
        // Straight into the inventory, so no collection fanfare interrupts the first scene.
        At(0.1, () =>
        {
            foreach (var part in state.Catalog.Parts.Values)
                if (part.Source == ItemSource.Gacha && part.Rarity <= Rarity.R && !state.Data.Inventory.ContainsKey(part.Id)) state.Data.Inventory[part.Id] = 1;
            state.Data.Currencies.Treats = Math.Max(state.Data.Currencies.Treats, 5);
            // Collection fanfare would talk over the captions: every milestone is already banked.
            for (int k = Balance.MilestoneStep; k <= 400; k += Balance.MilestoneStep) state.Data.ClaimedMilestones.Add("disc" + k);
            foreach (var set in state.Catalog.Parts.Values.Where(p => p.Set != null).Select(p => p.Set!).Distinct()) state.Data.ClaimedMilestones.Add("set:" + set);
        });

        // 1. Meet the buddy.
        At(0.0, () => { if (Oc() is { } id) { state.SetMode(id, Mode.Stand); state.SetX(id, 0.68f); } });
        Caption(0.9, 4.2, "trailer.c1");
        At(1.4, () => { if (overlay.PrimaryPet is { Oc: { } oc } v) v.Say(tr.Fill("line.welcome", oc, Mood.Happy), 5.4); });
        Caption(4.2, 8.4, "trailer.c2");
        At(2.7, () => PointTo(overlay.TouchPoint(true), 0.8));
        At(3.6, () => { _pointer.Click(_time); overlay.TrailerTouch(true); });
        At(4.5, () => { _pointer.Click(_time); overlay.TrailerTouch(true); });
        At(4.9, () => PointTo(overlay.TouchPoint(false), 0.5));
        At(5.5, () => { _pointer.Click(_time); overlay.TrailerTouch(false); });
        At(6.3, () => PointTo(overlay.TouchPoint(true), 0.5));
        At(6.9, () => { _pointer.Click(_time); overlay.TrailerTouch(true); });
        At(7.4, () => Emote("heart", 2.2));

        // 2. Typing in row mode.
        Caption(8.6, 15.4, "trailer.c3");
        At(8.7, () => { _aim = null; _pointer.Leave(_time); if (Oc() is { } id) state.SetMode(id, Mode.Row); if (_app.MainOverlay is { } o) o.ToastLift = 370; });
        var keys = new Random(11);
        for (double t = 9.6; t < 15.0; t += 0.07 + keys.NextDouble() * 0.22)
        {
            bool left = keys.Next(2) == 0;
            At(t, () => _app.PostKeystroke(left));
        }
        At(12.3, () => _app.BeginFocus(25));

        // 3. Peeking from a corner. A buddy walks at about 240 px a second and the corner is some 900 px
        //    from the middle of the row, so it sets off the moment the typing stops and arrives at 19.2.
        Caption(15.7, 20.7, "trailer.c4");
        At(15.4, () =>
        {
            state.StopFocus();
            if (_app.MainOverlay is { } o) o.ToastLift = 0;
            if (Oc() is { } id) state.SetMode(id, Mode.Corner);
            if (overlay.PrimaryPet is { } v) { v.Peek = 0; v.PeekTarget = 0; v.NextPeekAt = 1e9; }
        });
        At(17.0, () => { if (overlay.PrimaryPet is { } v) v.PeekTarget = 1; });
        At(19.3, () => Emote("question", 1.6));
        At(19.8, () => Say("line.idle", 3.4, 3));

        // 4. The capsule machine.
        Caption(21.3, 30.2, "trailer.c5");
        At(21.0, () => { state.AddCoins(6000); OpenStudio("capsule"); _aim = null; _pointer.Leave(_time); if (_app.MainOverlay is { } o) o.ToastLift = 0; });
        At(22.5, () => PointToButton(() => T("capsule.pull1", ("n", Balance.CapsuleCost)), 0.8));
        At(23.4, () => Press(() => T("capsule.pull1", ("n", Balance.CapsuleCost))));
        At(25.8, () => PointToButton(() => T("capsule.pull10", ("n", Balance.CapsuleTenCost)), 0.9));
        At(26.8, () => Press(() => T("capsule.pull10", ("n", Balance.CapsuleTenCost))));

        // 5. Dressing up.
        Caption(30.5, 38.4, "trailer.c6");
        At(30.7, () => PointToButton(() => T("tab.dressup"), 0.8));
        At(31.6, () => Press(() => T("tab.dressup")));
        At(32.7, () => PointToButton(() => T("buddies.randomLook"), 0.8));
        At(33.6, () => Press(() => T("buddies.randomLook")));
        At(35.4, () => Press(() => T("buddies.randomLook")));
        At(37.0, () => Press(() => T("buddies.randomLook")));

        // 6. Care and growth.
        Caption(38.7, 46.1, "trailer.c7");
        At(38.9, () => PointToButton(() => T("tab.buddies"), 0.8));
        At(39.8, () => Press(() => T("tab.buddies")));
        At(41.0, () => PointToButton(() => T("menu.pet"), 0.8));
        At(41.9, () => Press(() => T("menu.pet")));
        At(42.9, () => PointToButton(() => T("menu.feed", ("n", state.Data.Currencies.Treats)), 0.6));
        At(43.6, () => Press(() => T("menu.feed", ("n", state.Data.Currencies.Treats))));
        At(44.6, () => { if (state.SelectedOc is { } oc) state.AddExp(oc, 160); });
        At(45.4, () => { _aim = null; Press(() => T("gift.claim")); });

        // 7. Back on the desktop: the buddy walks home to the spot where the film found it and waves
        //    (the walk takes 2.3 s), then the title card.
        Caption(47.2, 52.2, "trailer.c8");
        At(46.2, () => { CloseStudio(); if (Oc() is { } id) state.SetMode(id, Mode.Stand); });
        At(48.9, () => PlayAct(Act.Wave));
        At(49.5, () => Emote("heart", 2.6));
        At(_outroAt - 1.2, () => _app.MainOverlay?.PrimaryPet?.HideBubble());
    }

    // ---- finding one's way around the studio -------------------------------------------------

    private static IEnumerable<Node> Descendants(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            yield return child;
            foreach (var grandchild in Descendants(child)) yield return grandchild;
        }
    }

    /// <summary>
    /// The studio's button labelled <paramref name="text"/>, preferring one that is on screen: a page
    /// can offer the same action twice and the first one found may be scrolled out of view.
    /// </summary>
    private Button? FindButton(string text)
    {
        if (!_app.Studio.Visible) return null;
        var onScreen = new Rect2(Vector2.Zero, (Vector2)_app.Studio.Size);
        Button? fallback = null;
        foreach (var b in Descendants(_app.Studio).OfType<Button>())
        {
            if (!b.IsVisibleInTree() || !b.Text.Contains(text, StringComparison.Ordinal)) continue;
            if (onScreen.Encloses(b.GetGlobalRect())) return b;
            fallback ??= b;
        }
        return fallback;
    }

    /// <summary>
    /// The centre of the studio's button labelled <paramref name="text"/>, in stage coordinates (in a
    /// recording the studio is embedded in the stage), or null while the button is not on screen.
    /// </summary>
    private Vector2? ButtonRect(string text)
    {
        if (FindButton(text) is not { } b) return null;
        var rect = b.GetGlobalRect();
        return new Rect2(Vector2.Zero, (Vector2)_app.Studio.Size).Encloses(rect) ? (Vector2)_app.Studio.Position + rect.GetCenter() : null;
    }

    private void Press(Func<string> text)
    {
        string label = text();
        if (FindButton(label) is not { } b)
        {
            GD.PushWarning($"trailer: no button for '{label}'");
            return;
        }
        if (ButtonRect(label) is { } now) _pointer.LandOn(now);
        _pointer.Click(_time);
        b.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>The wordmark drawn by tools/store_art.py, or plain type until it has been generated.</summary>
    private static Control BuildLogo(Control.MouseFilterEnum ignore)
    {
        string path = ProjectSettings.GlobalizePath("res://assets/branding/logo-white.png");
        if (FileAccess.FileExists(path) && Image.LoadFromFile(path) is { } image)
        {
            var texture = ImageTexture.CreateFromImage(image);
            return new TextureRect
            {
                Texture = texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(1100, 1100 * texture.GetHeight() / texture.GetWidth()), MouseFilter = ignore,
            };
        }
        var fallback = new Label { Text = "DeskNest", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = ignore };
        fallback.AddThemeFontSizeOverride("font_size", 190);
        fallback.AddThemeColorOverride("font_color", Colors.White);
        return fallback;
    }

    private Control BuildOutro()
    {
        const Control.MouseFilterEnum ignore = Control.MouseFilterEnum.Ignore;
        var root = new Control { AnchorRight = 1f, AnchorBottom = 1f, MouseFilter = ignore, Visible = false };
        root.AddChild(new OutroBackdrop { AnchorRight = 1f, AnchorBottom = 1f, MouseFilter = ignore });

        var box = new VBoxContainer
        {
            Theme = Ui.Theme,
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            GrowHorizontal = Control.GrowDirection.Both, GrowVertical = Control.GrowDirection.Both,
            Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = ignore,
        };
        box.AddThemeConstantOverride("separation", 26);

        box.AddChild(BuildLogo(ignore));

        var pillRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = ignore };
        var pill = new PanelContainer { MouseFilter = ignore };
        pill.AddThemeStyleboxOverride("panel", Ui.StyleFlat(Ui.Primary, 40));
        var demo = new Label { Text = "DEMO", MouseFilter = ignore };
        demo.AddThemeFontSizeOverride("font_size", 36);
        demo.AddThemeColorOverride("font_color", Ui.OnPrimary);
        pill.AddChild(demo);
        pillRow.AddChild(pill);
        box.AddChild(pillRow);

        var tagline = new Label { Name = "Tagline", HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = ignore };
        tagline.AddThemeFontSizeOverride("font_size", 42);
        tagline.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.92f));
        box.AddChild(tagline);

        root.AddChild(box);
        return root;
    }
}

/// <summary>The painted desktop the trailer plays on: pastel wallpaper, two abstract windows, a taskbar.</summary>
internal sealed partial class TrailerDesk : Control
{
    private readonly GradientTexture2D _wall = new()
    {
        Gradient = new Gradient { Colors = [new Color("#dde5ff"), new Color("#f4e8ff"), new Color("#ffe2ea")], Offsets = [0f, 0.52f, 1f] },
        Width = 8, Height = 1024, FillFrom = Vector2.Zero, FillTo = new Vector2(0, 1),
    };

    /// <summary>The window that is (about to be) floating over the desktop, or null for none.</summary>
    public void ShadowBehind(Rect2? window)
    {
        _window = window;
        QueueRedraw();
    }

    private Rect2? _window;

    public override void _Draw()
    {
        Vector2 s = Size;
        DrawTextureRect(_wall, new Rect2(Vector2.Zero, s), false);
        if (_window is { } w)
            for (int i = 14; i >= 1; i--)
            {
                var r = w.Grow(i * 2.4f);
                Round(new Rect2(r.Position + new Vector2(0, 16), r.Size), new Color(0.12f, 0.07f, 0.24f, 0.028f), 26);
            }
        Blob(new Vector2(s.X * 0.16f, s.Y * 0.30f), 360, new Color("#7c6cf0", 0.20f));
        Blob(new Vector2(s.X * 0.86f, s.Y * 0.20f), 320, new Color("#ff9fb0", 0.22f));
        Blob(new Vector2(s.X * 0.62f, s.Y * 0.80f), 420, new Color("#7fd1ae", 0.16f));
        Window(new Rect2(110, 120, 700, 470), new Color("#ffffff", 0.92f), true);
        Window(new Rect2(1010, 96, 520, 300), new Color("#fff7e0", 0.88f), false);

        float top = s.Y - TrailerDirector.Taskbar;
        DrawRect(new Rect2(0, top, s.X, TrailerDirector.Taskbar), new Color("#1c1a2e", 0.95f));
        DrawLine(new Vector2(0, top), new Vector2(s.X, top), new Color(1, 1, 1, 0.10f));
        string[] iconColors = ["#7fd1ae", "#8ecae8", "#ffd166", "#ff9fb0"];
        for (int i = 0; i < iconColors.Length; i++)
            Round(new Rect2(30 + i * 60, top + 14, 36, 36), new Color(iconColors[i], 0.92f), 10);

        // A search pill with a magnifier, then the clock and the DeskNest tray icon.
        Round(new Rect2(s.X / 2 - 190, top + 14, 380, 36), new Color(1, 1, 1, 0.10f), 18);
        DrawArc(new Vector2(s.X / 2 - 168, top + 31), 7, 0, Mathf.Tau, 24, new Color(1, 1, 1, 0.6f), 2, true);
        DrawLine(new Vector2(s.X / 2 - 163, top + 36), new Vector2(s.X / 2 - 157, top + 42), new Color(1, 1, 1, 0.6f), 2, true);
        DrawString(Ui.Font, new Vector2(s.X - 150, top + 28), "10:24", HorizontalAlignment.Left, -1, 17, Colors.White);
        DrawString(Ui.Font, new Vector2(s.X - 150, top + 51), "2026/12/17", HorizontalAlignment.Left, -1, 13, new Color(1, 1, 1, 0.7f));
        DrawCircle(new Vector2(s.X - 200, top + 30), 11, new Color("#c9bfff"));
        DrawCircle(new Vector2(s.X - 209, top + 21), 5, new Color("#c9bfff"));
        DrawCircle(new Vector2(s.X - 191, top + 21), 5, new Color("#c9bfff"));
        DrawCircle(new Vector2(s.X - 204, top + 29), 1.8f, new Color("#3a2f5c"));
        DrawCircle(new Vector2(s.X - 196, top + 29), 1.8f, new Color("#3a2f5c"));
        DrawArc(new Vector2(s.X - 200, top + 32), 4, 0.3f, Mathf.Pi - 0.3f, 12, new Color("#3a2f5c"), 1.6f, true);
    }

    /// <summary>A soft-edged disc built from many faint discs: cheap bloom without a shader.</summary>
    private void Blob(Vector2 centre, float radius, Color colour)
    {
        for (int i = 15; i >= 0; i--)
        {
            float k = i / 15f;
            DrawCircle(centre, radius * (0.35f + 0.65f * k), new Color(colour, colour.A * 0.09f));
        }
    }

    /// <summary>An abstract application window: title strip with three dots and a body of "text" bars.</summary>
    private void Window(Rect2 r, Color tint, bool code)
    {
        var bar = code ? new Color("#eef0ff", 0.95f) : new Color("#fff1cc", 0.95f);
        Round(r, tint, 18);
        Round(new Rect2(r.Position, new Vector2(r.Size.X, 64)), bar, 18);
        DrawRect(new Rect2(r.Position + new Vector2(0, 44), new Vector2(r.Size.X, 20)), tint);
        string[] dots = ["#ff6b6b", "#ffd166", "#7fd1ae"];
        for (int i = 0; i < dots.Length; i++) DrawCircle(r.Position + new Vector2(26 + i * 22, 22), 6, new Color(dots[i], 0.85f));
        string[] inks = code ? ["#b9b0ff", "#9fd3f4", "#a8e5c5"] : ["#d9cdb0", "#d9cdb0", "#d9cdb0"];
        for (int i = 0; i < 9; i++)
        {
            float y = r.Position.Y + 84 + i * 40;
            if (y + 14 > r.End.Y - 12) break;
            float width = code ? 110 + (i * 137) % 440 : 150 + (i * 211) % 300;
            Round(new Rect2(r.Position.X + 34 + (code ? i % 3 * 26 : 0), y, width, 14), new Color(inks[i % inks.Length], 0.55f), 7);
        }
    }

    private void Round(Rect2 r, Color colour, int radius) => DrawStyleBox(Ui.StyleFlat(colour, radius), r);
}

/// <summary>The pointer that stands in for the player's hand: glides to a target and clicks.</summary>
internal sealed partial class TrailerPointer : Node2D
{
    private static readonly Vector2[] Arrow =
        [new(0, 0), new(0, 30), new(7.5f, 23), new(13, 35), new(19, 32.5f), new(13.5f, 21), new(22, 20)];

    private Vector2 _from, _to;
    private double _start, _duration = -1, _clickAt = -10, _now;

    public TrailerPointer()
    {
        ZIndex = 1000;
        Visible = false;
    }

    public Vector2 Target => _to;

    /// <summary>Where the pointer's window sits on the stage. Targets are given in stage coordinates.</summary>
    public Vector2 Origin { get; set; }

    public void GlideTo(Vector2 to, double seconds, double now, Vector2? from = null)
    {
        // First appearance: drift in from below and to the right, as a real hand would.
        _from = from ?? (Visible ? Position : to + new Vector2(420, 300));
        _to = to;
        _start = now;
        _duration = Math.Max(0.05, seconds);
        Visible = true;
    }

    /// <summary>Jump: used for the click ring, which must sit on the button as it is laid out right now.</summary>
    public void LandOn(Vector2 to)
    {
        _from = _to = to;
        _duration = -1;
        Position = to - Origin;
    }

    public void Leave(double now) => GlideTo(new Vector2(TrailerDirector.StageWidth + 200, TrailerDirector.StageHeight + 200), 0.7, now);

    public void Click(double now) => _clickAt = now;

    public void Step(double now)
    {
        _now = now;
        if (_duration > 0)
        {
            float k = Mathf.Clamp((float)((now - _start) / _duration), 0, 1);
            Position = _from.Lerp(_to, 1 - MathF.Pow(1 - k, 3)) - Origin;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        double since = _now - _clickAt;
        float press = since is >= 0 and < 0.45 ? 1 - (float)(since / 0.45) : 0;
        if (press > 0)
        {
            DrawArc(Vector2.Zero, 14 + 46 * (1 - press), 0, Mathf.Tau, 48, new Color(1, 1, 1, 0.9f * press), 4, true);
            DrawArc(Vector2.Zero, 14 + 46 * (1 - press), 0, Mathf.Tau, 48, new Color(0.49f, 0.42f, 0.94f, 0.5f * press), 7, true);
        }
        Scale = Vector2.One * (1 - 0.16f * press) * 1.7f;
        var shadow = new Vector2[Arrow.Length];
        for (int i = 0; i < Arrow.Length; i++) shadow[i] = Arrow[i] + new Vector2(3, 4);
        DrawColoredPolygon(shadow, new Color(0, 0, 0, 0.22f));
        DrawColoredPolygon(Arrow, Colors.White);
        DrawPolyline([.. Arrow, Arrow[0]], new Color(0.2f, 0.14f, 0.36f), 2.2f, true);
    }
}

/// <summary>Dimmed desktop with a soft glow behind the title card.</summary>
internal sealed partial class OutroBackdrop : Control
{
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.09f, 0.06f, 0.17f, 0.84f));
        var centre = new Vector2(Size.X / 2, Size.Y * 0.47f);
        for (int i = 15; i >= 0; i--)
        {
            float k = i / 15f;
            DrawCircle(centre, 640 * (0.3f + 0.7f * k), new Color(0.49f, 0.42f, 0.94f, 0.035f));
        }
    }
}
