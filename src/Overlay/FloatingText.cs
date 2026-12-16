using Godot;

namespace DeskNest.Overlay;

/// <summary>Short text that rises from a character and fades: "+3", "LEVEL UP!", "+2 exp".</summary>
public sealed partial class FloatingText : Label
{
    private float _age;
    private float _life = 1.3f;
    private Vector2 _origin;
    private const float Rise = 46f;

    public static FloatingText Spawn(Node parent, string text, Vector2 origin, Color color, Font font, int fontSize, float life = 1.3f)
    {
        var ft = new FloatingText
        {
            Text = text,
            _origin = origin,
            _life = life,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 80,
            TopLevel = true,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        ft.AddThemeFontOverride("font", font);
        ft.AddThemeFontSizeOverride("font_size", fontSize);
        ft.AddThemeColorOverride("font_color", color);
        ft.AddThemeColorOverride("font_outline_color", new Color(1, 1, 1, 0.95f));
        ft.AddThemeConstantOverride("outline_size", 6);
        parent.AddChild(ft);
        return ft;
    }

    public override void _Process(double delta)
    {
        _age += (float)delta;
        float k = _age / _life;
        if (k >= 1)
        {
            QueueFree();
            return;
        }
        float pop = k < 0.15f ? 0.6f + 2.6f * k : 1f;
        Scale = new Vector2(pop, pop);
        // Scale pivots at the top-left; nudge so the text stays centred on its origin while it pops.
        Position = new Vector2(_origin.X - Size.X * pop / 2, _origin.Y - Rise * k - Size.Y * pop / 2);
        Modulate = new Color(1, 1, 1, k < 0.7f ? 1 : 1 - (k - 0.7f) / 0.3f);
    }
}
