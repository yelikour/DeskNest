using Godot;

namespace DeskNest.Pet;

/// <summary>
/// The two paws that drum on the keyboard in row mode. Drawn in code so it works with any art pack;
/// a pack's own hands can later replace it through the rig's arm sprites.
/// </summary>
public sealed partial class HandView : Node2D
{
    private static readonly Vector2 LeftRest = new(-27, -93);
    private static readonly Vector2 RightRest = new(27, -93);

    public Color Skin { get; set; } = new("#ffe9dc");
    public Color Outline { get; set; } = new("#b39a8c");
    /// <summary>0 = resting on the keys, 1 = just struck.</summary>
    public float StrikeL { get; set; }
    public float StrikeR { get; set; }

    public override void _Draw()
    {
        DrawPaw(LeftRest with { Y = LeftRest.Y + 10 * StrikeL }, StrikeL);
        DrawPaw(RightRest with { Y = RightRest.Y + 10 * StrikeR }, StrikeR);
    }

    private void DrawPaw(Vector2 centre, float strike)
    {
        var size = new Vector2(30 - 4 * strike, 22 + 5 * strike);
        var rect = new Rect2(centre - size / 2, size);
        var outline = new StyleBoxFlat
        {
            BgColor = Outline,
            CornerRadiusTopLeft = 11, CornerRadiusTopRight = 11,
            CornerRadiusBottomLeft = 11, CornerRadiusBottomRight = 11,
        };
        var fill = new StyleBoxFlat
        {
            BgColor = Skin,
            CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9,
            CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9,
        };
        outline.Draw(GetCanvasItem(), rect.Grow(2.5f));
        fill.Draw(GetCanvasItem(), rect);
    }

    public void Refresh() => QueueRedraw();
}
