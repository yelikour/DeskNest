using DeskNest.App;
using Godot;

namespace DeskNest.Overlay;

/// <summary>The little counter board at the end of the row: today's keystrokes and progress to the next reward.</summary>
public sealed partial class KeystrokeSign : PanelContainer
{
    private readonly Label _count;
    private readonly Label _caption;
    private readonly ProgressBar _bar;

    public KeystrokeSign()
    {
        Theme = Ui.Theme;
        TopLevel = true;
        ZIndex = 45;
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddThemeStyleboxOverride("panel", Ui.Card(dark: true, radius: 14));

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 2);
        _count = new Label
        {
            Text = "0",
            HorizontalAlignment = HorizontalAlignment.Center,
            Theme = Ui.Theme,
        };
        _count.AddThemeFontSizeOverride("font_size", 22);
        _count.AddThemeColorOverride("font_color", Ui.Gold);
        _caption = new Label { HorizontalAlignment = HorizontalAlignment.Center, Theme = Ui.Theme };
        _caption.AddThemeFontSizeOverride("font_size", 12);
        _caption.AddThemeColorOverride("font_color", new Color("#ffffffc0"));
        _bar = new ProgressBar { MinValue = 0, MaxValue = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(120, 8), Theme = Ui.Theme };
        box.AddChild(_count);
        box.AddChild(_caption);
        box.AddChild(_bar);
        AddChild(box);
    }

    public void SetValues(long count, float progress, string caption)
    {
        _count.Text = count.ToString("N0");
        _caption.Text = caption;
        _bar.Value = Math.Clamp(progress, 0, 1);
    }

    /// <summary>Pin it above the left end of the row, or top-left when the row is centred narrowly.</summary>
    public void Place(float rowLeft, float rowTop, Vector2 overlaySize)
    {
        float x = rowLeft - Size.X - 12;
        if (x < 8) x = 12;
        float y = rowTop - Size.Y - 10;
        if (y < 8) y = 8;
        Position = new Vector2(x, y);
    }
}
