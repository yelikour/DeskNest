using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>The capsule machine, drawn with plain shapes so it matches any theme.</summary>
public sealed partial class CapsuleMachine : Control
{
    private float _shake;
    private double _t;
    public bool Dispensing { get; set; }

    public CapsuleMachine()
    {
        CustomMinimumSize = new Vector2(340, 340);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Kick() => _shake = 1f;

    public override void _Process(double delta)
    {
        _t += delta;
        if (_shake > 0 || Dispensing)
        {
            _shake = MathF.Max(0, _shake - (float)delta * 1.6f);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        float cx = w / 2 + MathF.Sin((float)_t * 46) * 7f * _shake;
        float dome = MathF.Min(w, h) * 0.62f;
        var cy = dome / 2 + 18;

        // Base: the glass dome sits on it and hides the middle of its top edge.
        var body = new Rect2(cx - dome * 0.5f, cy + dome * 0.36f, dome, h - (cy + dome * 0.36f) - 14);
        Paint(Round(new Color("#3d3590"), 3), new Rect2(body.Position.X + 14, body.End.Y - 1, 26, 10));
        Paint(Round(new Color("#3d3590"), 3), new Rect2(body.End.X - 40, body.End.Y - 1, 26, 10));
        Paint(Round(new Color("#5b4fc7"), 16), body);

        // Dome
        DrawCircle(new Vector2(cx, cy), dome / 2 + 6, new Color("#3d3590"));
        DrawCircle(new Vector2(cx, cy), dome / 2, new Color("#e9f2ff"));
        // Capsules inside: two-tone pills in the rarity colours
        var pills = new (Vector2 Pos, Color A, Color B)[]
        {
            (new(-0.22f, 0.10f), Ui.Rarity(Rarity.N), Colors.White),
            (new(0.12f, -0.18f), Ui.Rarity(Rarity.R), Colors.White),
            (new(0.24f, 0.14f), Ui.Rarity(Rarity.S), Colors.White),
            (new(-0.02f, 0.22f), Ui.Rarity(Rarity.N), Ui.Gold),
            (new(-0.16f, -0.22f), Ui.Rarity(Rarity.SS), Colors.White),
            (new(0.02f, -0.02f), Ui.Rarity(Rarity.R), Ui.Gold),
        };
        foreach (var (pos, a, b) in pills)
        {
            var p = new Vector2(cx, cy) + pos * dome + Vector2.FromAngle((float)_t * 9 + pos.X * 20) * 3f * _shake;
            float r = dome * 0.1f;
            DrawCircle(p, r, a);
            DrawArc(p, r, 0, MathF.PI, 24, b);
            DrawCircle(p + new Vector2(0, -r * 0.4f), r * 0.8f, b);
            DrawArc(p, r, 0, MathF.Tau, 32, new Color(0, 0, 0, 0.18f), 2);
        }
        // Glass highlight
        DrawArc(new Vector2(cx, cy), dome / 2 - 14, MathF.PI * 1.08f, MathF.PI * 1.42f, 24, new Color(1, 1, 1, 0.8f), 7);

        // Coin slot on the left of the base, clear of the dome's rim
        Paint(Round(new Color("#ffc247"), 4), new Rect2(body.Position.X + 16, body.Position.Y + 38, 34, 10));
        // Knob on the right, spinning while the machine shakes
        var knob = new Vector2(body.End.X - 38, body.Position.Y + 44);
        DrawCircle(knob, 21, new Color("#3d3590"));
        DrawCircle(knob, 15, new Color("#ffc247"));
        DrawLine(knob, knob + Vector2.FromAngle((float)_t * 14) * 12, new Color("#3d3590"), 4);
        // Outlet along the bottom of the base
        Paint(Round(new Color("#1f1a40"), 15), new Rect2(body.Position.X + 24, body.End.Y - 44, body.Size.X - 48, 30));
    }

    private StyleBoxFlat Round(Color c, int radius) => Ui.StyleFlat(c, radius);

    private void Paint(StyleBox sb, Rect2 rect) => sb.Draw(GetCanvasItem(), rect);
}

/// <summary>"Capsule" tab: spend coins on capsules, watch them drop, collect the pieces.</summary>
public sealed partial class CapsuleView : TabView
{
    public override string Id => "capsule";

    private CapsuleMachine? _machine;
    private readonly List<(PartDef Part, bool New)> _lastPull = [];
    private bool _kickOnBuild;

    public override void Build()
    {
        Clear();
        var root = Row(24);
        AddChild(root);

        var left = Col(12);
        left.CustomMinimumSize = new Vector2(400, 0);
        _machine = new CapsuleMachine();
        if (_kickOnBuild)
        {
            _machine.Kick();
            _kickOnBuild = false;
        }
        left.AddChild(_machine);

        var pulls = Row(10);
        pulls.AddChild(Expand(PullButton(T("capsule.pull1", ("n", Balance.CapsuleCost)), 1)));
        var ten = Ui.PrimaryButton(T("capsule.pull10", ("n", Balance.CapsuleTenCost)));
        ten.Pressed += () => Pull(10);
        ten.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        pulls.AddChild(ten);
        left.AddChild(pulls);

        var pity = State.Data.Pity;
        var info = Col(4);
        info.AddChild(L(T("capsule.pity", ("s", Balance.PityS - pity.SinceS), ("ss", Balance.PitySS - pity.SinceSS)), 13, Ui.InkMuted));
        info.AddChild(L(T("capsule.total", ("n", pity.Total)), 13, Ui.InkMuted));
        var rates = Row(14);
        foreach (var (rarity, rate) in Balance.Rates)
            rates.AddChild(L($"{rarity}  {rate:P1}", 14, Ui.Rarity(rarity)));
        info.AddChild(rates);
        left.AddChild(info);
        root.AddChild(Card(left));

        root.AddChild(Expand(BuildResults()));
    }

    private Button PullButton(string text, int count)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
        b.Pressed += () => Pull(count);
        return b;
    }

    private void Pull(int count)
    {
        _lastPull.Clear();
        State.Emitted += Capture;
        try
        {
            State.Draw(count);
        }
        catch (GameRuleException e)
        {
            App.Toast(T(e.Reason));
            return;
        }
        finally
        {
            State.Emitted -= Capture;
        }
        _kickOnBuild = true;
        App.Sfx.Play(Sfx.Kind.Capsule);
        Build();

        void Capture(IReadOnlyList<GameEvent> events)
        {
            foreach (var e in events)
            {
                if (e.Kind == EventKind.Item && e.ItemId != null && State.Catalog.Find(e.ItemId) is { } part)
                {
                    bool isNew = State.Owns(part) && State.CountOwned(part.Id) == 1;
                    _lastPull.Add((part, isNew));
                }
            }
        }
    }

    private Control BuildResults()
    {
        var col = Col(10);
        col.AddChild(Ui.Heading(T("capsule.results"), 18));
        if (_lastPull.Count == 0)
        {
            col.AddChild(Hint(T("capsule.hint"), 14));
            return col;
        }
        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        foreach (var (part, isNew) in _lastPull)
        {
            var cell = new PanelContainer();
            var color = Ui.Rarity(part.Rarity);
            var sb = Ui.StyleFlat(Ui.RarityBg(part.Rarity), 12);
            sb.BorderColor = color;
            sb.BorderWidthLeft = sb.BorderWidthTop = sb.BorderWidthRight = sb.BorderWidthBottom = 2;
            cell.AddThemeStyleboxOverride("panel", sb);
            var box = Col(2);
            var icon = new TextureRect
            {
                Texture = App.Art.Thumbnail(part, State.Catalog.Base, State.Catalog),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(104, 104),
            };
            var name = new Label { Text = (isNew ? "NEW  " : "") + PartName(part), HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(120, 34) };
            name.AddThemeFontSizeOverride("font_size", 12);
            name.AddThemeColorOverride("font_color", isNew ? Ui.Danger : Ui.InkStrong);
            box.AddChild(icon);
            box.AddChild(name);
            cell.AddChild(box);
            grid.AddChild(cell);
        }
        col.AddChild(grid);
        var c = State.Data.Currencies;
        col.AddChild(L(T("capsule.after", ("coins", c.Coins.ToString("N0")), ("shards", c.Shards)), 13, Ui.InkMuted));
        return col;
    }
}
