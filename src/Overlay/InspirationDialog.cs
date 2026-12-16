using DeskNest.App;
using Godot;

namespace DeskNest.Overlay;

/// <summary>
/// A choice card shown next to a character that had an idea ("!").
/// Clicking an option resolves the inspiration; the bubble then shows the character's reply.
/// </summary>
public sealed partial class InspirationDialog : PanelContainer
{
    public event Action<int>? Chosen;
    public event Action? Dismissed;

    private readonly Label _name;
    private readonly Label _text;
    private readonly VBoxContainer _options;

    public PetView? Target { get; private set; }

    public InspirationDialog()
    {
        Theme = Ui.Theme;
        TopLevel = true;
        ZIndex = 90;
        Visible = false;
        AddThemeStyleboxOverride("panel", Ui.Card(dark: true));

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);

        var header = new HBoxContainer();
        _name = new Label { Text = "", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _name.AddThemeFontSizeOverride("font_size", 18);
        _name.AddThemeColorOverride("font_color", Ui.InkStrong);
        var close = new Button { Text = "x", Flat = true, CustomMinimumSize = new Vector2(34, 30), FocusMode = FocusModeEnum.None, TooltipText = "close" };
        close.Pressed += () => Dismissed?.Invoke();
        header.AddChild(_name);
        header.AddChild(close);

        _text = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(300, 0) };
        _text.AddThemeFontSizeOverride("font_size", 16);
        _text.AddThemeColorOverride("font_color", Ui.Ink);

        _options = new VBoxContainer();
        _options.AddThemeConstantOverride("separation", 6);

        box.AddChild(header);
        box.AddChild(_text);
        box.AddChild(_options);
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 18);
        margin.AddThemeConstantOverride("margin_right", 18);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 16);
        margin.AddChild(box);
        AddChild(margin);
    }

    public bool IsOpen => Visible;

    public void Open(PetView target, string title, string text, IReadOnlyList<string> options)
    {
        Target = target;
        _name.Text = title;
        _text.Text = text;
        foreach (var c in _options.GetChildren()) _options.RemoveChild(c);
        for (int i = 0; i < options.Count; i++)
        {
            int index = i;
            var b = new Button { Text = options[i], Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
            b.AddThemeFontSizeOverride("font_size", 15);
            b.Pressed += () => Chosen?.Invoke(index);
            _options.AddChild(b);
        }
        Visible = true;
        ResetSize();
    }

    public void Close() => Visible = false;

    /// <summary>Keep the card beside the character and inside the overlay.</summary>
    public void Follow(PetView v, Vector2 overlaySize)
    {
        float scale = v.Size;
        Vector2 head = v.Pos + new Vector2(0, v.Rig.HeadTop * scale);
        float x = v.Pos.X < overlaySize.X / 2 ? v.Pos.X + 90 * scale : v.Pos.X - 90 * scale - Size.X;
        float y = head.Y;
        x = Math.Clamp(x, 8, Math.Max(8, overlaySize.X - Size.X - 8));
        y = Math.Clamp(y, 8, Math.Max(8, overlaySize.Y - Size.Y - 8));
        Position = new Vector2(x, y);
    }

    public Rect2 InteractiveRect => new(Position, Size);
}
