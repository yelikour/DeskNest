using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>
/// One page of the studio. <see cref="Build"/> constructs the whole page from state and is
/// called again whenever state changes, so views never need to patch themselves.
/// </summary>
public abstract partial class TabView : Control
{
    public abstract string Id { get; }

    protected GameApp App => GameApp.Instance;
    protected GameState State => GameApp.Instance.State;
    protected I18n Txt => State.I18n;
    protected Oc? Oc => State.SelectedOc;

    protected TabView()
    {
        AnchorRight = 1f;
        AnchorBottom = 1f;
        MouseFilter = MouseFilterEnum.Pass;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        // A page is a plain Control, so its single root container is pinned to the full page area;
        // without this it would keep its minimum size and hug the top-left corner.
        ChildEnteredTree += node =>
        {
            if (node is Control c) c.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        };
    }

    /// <summary>The page is as big as its content, which is what lets the studio's outer scroll appear.</summary>
    public override Vector2 _GetMinimumSize()
    {
        Vector2 min = Vector2.Zero;
        foreach (var child in GetChildren())
            if (child is Control c && c.Visible) min = min.Max(c.GetCombinedMinimumSize());
        return min;
    }

    public abstract void Build();

    /// <summary>Cheap updates between rebuilds (timers, counters).</summary>
    public virtual void RefreshLight() { }

    protected void Clear()
    {
        foreach (var c in GetChildren())
        {
            RemoveChild(c);
            c.QueueFree();
        }
    }

    protected string T(string key) => Txt.T(key);

    protected string T(string key, params (string, object?)[] args) => Txt.T(key, args);

    protected string PartName(PartDef p) => Txt.Has(p.NameKey) ? Txt.T(p.NameKey) : p.Leaf.Replace('-', ' ');

    protected Oc RequireOc() => Oc ?? throw new GameRuleException("error.ocNotFound");

    /// <summary>Run a state change and surface rule violations as a toast instead of crashing.</summary>
    protected void Try(Action action)
    {
        try
        {
            action();
        }
        catch (GameRuleException e)
        {
            App.Toast(T(e.Reason));
        }
    }

    // ---- small builders -----------------------------------------------------------------

    protected static VBoxContainer Col(int separation = 10)
    {
        var c = new VBoxContainer();
        c.AddThemeConstantOverride("separation", separation);
        return c;
    }

    protected static HBoxContainer Row(int separation = 10)
    {
        var c = new HBoxContainer();
        c.AddThemeConstantOverride("separation", separation);
        return c;
    }

    protected static PanelContainer Card(params Control[] children)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", Ui.Card());
        if (children.Length == 1) card.AddChild(children[0]);
        else
        {
            var box = Col();
            foreach (var c in children) box.AddChild(c);
            card.AddChild(box);
        }
        return card;
    }

    protected static Control Expand(Control c)
    {
        c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return c;
    }

    /// <summary>A one-line label. It keeps its natural width, which is what rows of chips and names need.</summary>
    protected static Label L(string text, int size = 15, Color? color = null)
    {
        var l = new Label { Text = text };
        if (size != 15) l.AddThemeFontSizeOverride("font_size", size);
        if (color != null) l.AddThemeColorOverride("font_color", color.Value);
        return l;
    }

    /// <summary>A sentence: wraps inside its column instead of pushing the page past the window edge.</summary>
    protected static Label Hint(string text, int size = 12)
    {
        var l = L(text, size, Ui.InkMuted);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    protected static Button Btn(string text, Action pressed, bool primary = false)
    {
        var b = primary ? Ui.PrimaryButton(text) : new Button { Text = text, FocusMode = FocusModeEnum.None };
        b.Pressed += pressed;
        return b;
    }

    protected static Control VSpace(float height) => new Control { CustomMinimumSize = new Vector2(0, height) };

    protected static ProgressBar Bar(float value, float max, Color? fill = null)
    {
        var bar = new ProgressBar { MinValue = 0, MaxValue = Math.Max(1, max), Value = value, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10) };
        if (fill != null) bar.AddThemeStyleboxOverride("fill", StyleFlat(fill.Value, 5));
        return bar;
    }

    protected static StyleBoxFlat StyleFlat(Color bg, int radius) => new()
    {
        BgColor = bg,
        CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
    };

    /// <summary>A labelled row: "Level 3" style stat lines and sliders.</summary>
    protected static GridContainer Grid(int columns, params (string Label, Control Widget)[] rows)
    {
        var g = new GridContainer { Columns = columns };
        g.AddThemeConstantOverride("h_separation", 14);
        g.AddThemeConstantOverride("v_separation", 8);
        foreach (var (label, widget) in rows)
        {
            g.AddChild(L(label, 14, Ui.InkMuted));
            widget.SizeFlagsHorizontal |= SizeFlags.ExpandFill;
            g.AddChild(widget);
        }
        return g;
    }
}
