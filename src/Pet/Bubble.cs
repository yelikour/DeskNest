using Godot;

namespace DeskNest.Pet;

/// <summary>A rounded speech bubble that floats above a character.</summary>
public sealed partial class Bubble : Control
{
    private readonly Label _label;
    private readonly PanelContainer _panel;
    private readonly StyleBoxFlat _style;
    private readonly Font _font;
    private readonly int _fontSize;

    public double HideAt { get; private set; } = -1;

    public Bubble(Font font, int fontSize)
    {
        _font = font;
        _fontSize = fontSize;
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 60;
        Visible = false;
        TopLevel = true; // positioned in overlay space, unaffected by the character's flip and squash

        _style = new StyleBoxFlat
        {
            BgColor = new Color(1, 1, 1, 0.97f),
            BorderColor = new Color(0.45f, 0.38f, 0.86f),
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 8, ContentMarginBottom = 8,
            ShadowColor = new Color(0.2f, 0.1f, 0.4f, 0.14f),
            ShadowSize = 8,
            ShadowOffset = new Vector2(0, 3),
        };
        _panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        _panel.AddThemeStyleboxOverride("panel", _style);
        _label = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _label.AddThemeFontOverride("font", font);
        _label.AddThemeFontSizeOverride("font_size", fontSize);
        _label.AddThemeColorOverride("font_color", new Color(0.2f, 0.16f, 0.32f));
        _panel.AddChild(_label);
        AddChild(_panel);
    }

    public bool IsShowing => Visible;

    public void ShowText(string text, double now, double seconds)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            HideNow();
            return;
        }
        if (text.Length > 160) text = text[..157] + "...";
        _label.Text = text;
        // Wrap only once the line would get too long.
        float natural = _font.GetStringSize(text, HorizontalAlignment.Left, -1, _fontSize).X + 32;
        _panel.CustomMinimumSize = new Vector2(MathF.Min(natural, 240), 0);
        _panel.Size = Vector2.Zero;
        Visible = true;
        HideAt = now + seconds;
        _refit = 3;
    }

    private int _refit;

    public void HideNow()
    {
        Visible = false;
        HideAt = -1;
    }

    /// <summary>Keep above the character's head, in overlay coordinates; slid sideways so it stays on screen.</summary>
    public void Follow(Vector2 headTop, Vector2 offset = default, float viewWidth = 0)
    {
        // A wrapping label only knows its height once it has its width, so the panel re-fits for a few
        // frames; otherwise the first bubble of a session keeps the height it had at zero width.
        if (_refit > 0)
        {
            _refit--;
            _panel.ResetSize();
        }
        var size = _panel.Size;
        float x = headTop.X - size.X / 2;
        if (viewWidth > 0) x = Math.Clamp(x, 10, Math.Max(10, viewWidth - size.X - 10));
        Position = new Vector2(x, headTop.Y - size.Y - 18) + offset;
    }
}
