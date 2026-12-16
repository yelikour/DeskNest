using DeskNest.Art;
using DeskNest.Core;
using Godot;

namespace DeskNest.Pet;

/// <summary>
/// A character built from layered sprites. Parts are parented to bone nodes
/// (back / body / armL / armR / head / front) so a <see cref="Pose"/> can move them together.
/// </summary>
public sealed partial class CharacterRig : Node2D
{
    /// <summary>Draw order of the face overlay: above eyes (40) and brows (50), below ears (60).</summary>
    private const float ExpressionLayer = 55f;

    private readonly PackLoader _art;
    private readonly ArtPack _pack;
    private readonly Node2D _back = new() { Name = "Back" };
    private readonly Node2D _body = new() { Name = "Body" };
    private readonly Node2D _armL = new() { Name = "ArmL" };
    private readonly Node2D _armR = new() { Name = "ArmR" };
    private readonly Node2D _head = new() { Name = "Head" };
    private readonly Node2D _front = new() { Name = "Front" };

    private readonly List<Sprite2D> _faceSprites = [];
    private readonly List<Sprite2D> _eyeSprites = [];
    private Sprite2D? _expressionSprite;
    private Emotion? _expression;
    private OcColors _colors = new();
    private string _lookKey = "";

    public CharacterRig(PackLoader art, ArtPack pack)
    {
        _art = art;
        _pack = pack;
        foreach (var n in new Node2D[] { _back, _body, _armL, _armR, _head, _front }) AddChild(n);
    }

    public ArtPack Pack => _pack;

    /// <summary>Where the head bone sits relative to the feet.</summary>
    public Vector2 NeckOffset => new(_pack.Neck.X - _pack.Origin.X, _pack.Neck.Y - _pack.Origin.Y);

    private Pt LeftPivot => _pack.Pivots.GetValueOrDefault(Slot.ArmL, new Pt(92, 152));
    private float RightPivotX => _pack.Width - LeftPivot.X;
    private Vector2 ArmLBase => new(LeftPivot.X - _pack.Origin.X, LeftPivot.Y - _pack.Origin.Y);
    private Vector2 ArmRBase => new(RightPivotX - _pack.Origin.X, LeftPivot.Y - _pack.Origin.Y);
    private Vector2 CanvasOrigin => new(-_pack.Origin.X, -_pack.Origin.Y);
    private Vector2 HeadOrigin => new(-_pack.Neck.X, -_pack.Neck.Y);

    public string LookKey => _lookKey;

    /// <summary>Stable key describing a look, used to skip rebuilding unchanged rigs.</summary>
    public static string KeyOf(IReadOnlyDictionary<Slot, string> slots, OcColors colors) =>
        string.Join("|", slots.OrderBy(kv => kv.Key).Select(kv => $"{(int)kv.Key}={kv.Value}"))
        + $"|{colors.Skin}.{colors.Hair}.{colors.Eye}.{colors.Accent}";

    /// <summary>Rebuild every sprite for a new look.</summary>
    public void SetLook(IReadOnlyDictionary<Slot, string> slots, OcColors colors, Catalog catalog)
    {
        _colors = colors;
        _lookKey = KeyOf(slots, colors);
        Clear(_back); Clear(_body); Clear(_armL); Clear(_armR); Clear(_head); Clear(_front);
        _faceSprites.Clear();
        _eyeSprites.Clear();
        _expressionSprite = null;

        var byGroup = new Dictionary<SlotGroup, List<(PartDef Part, Sprite2D Sprite)>>();
        void Add(SlotGroup group, PartDef part, Sprite2D sprite)
        {
            if (!byGroup.TryGetValue(group, out var list)) byGroup[group] = list = [];
            list.Add((part, sprite));
        }

        foreach (var (slot, partId) in slots)
        {
            if (catalog.Find(partId) is not { } part) continue;
            var sprite = new Sprite2D { Texture = _art.Part(part, _pack, colors), Centered = false, Name = slot.ToString() };
            var group = Catalog.GroupOf(slot);
            switch (group)
            {
                case SlotGroup.ArmL or SlotGroup.ArmR:
                    // Limb sprites are positioned so the shoulder pivot is the bone origin.
                    sprite.Position = new Vector2(-(slot == Slot.ArmR ? RightPivotX : LeftPivot.X), -LeftPivot.Y);
                    break;
                case SlotGroup.Head:
                    sprite.Position = HeadOrigin;
                    if (slot is Slot.Eyes or Slot.Brows or Slot.Mouth) _faceSprites.Add(sprite);
                    if (slot == Slot.Eyes) _eyeSprites.Add(sprite);
                    break;
                default:
                    sprite.Position = CanvasOrigin;
                    break;
            }
            Add(group, part, sprite);
        }

        // The right arm mirrors the left one when the look has no dedicated part for it.
        if (!slots.ContainsKey(Slot.ArmR) && slots.TryGetValue(Slot.ArmL, out var armId) && catalog.Find(armId) is { } armPart)
            Add(SlotGroup.ArmR, armPart, Mirrored(_art.Part(armPart, _pack, colors), "ArmR"));
        if (slots.TryGetValue(Slot.Sleeves, out var sleeveId) && catalog.Find(sleeveId) is { } sleevePart)
            Add(SlotGroup.ArmR, sleevePart, Mirrored(_art.Part(sleevePart, _pack, colors), "SleevesR"));

        Sprite2D Mirrored(Texture2D tex, string name) => new()
        {
            Texture = tex, Centered = false, Name = name,
            Position = new Vector2(LeftPivot.X, -LeftPivot.Y), Scale = new Vector2(-1, 1),
        };

        foreach (var (group, list) in byGroup)
        {
            Node2D parent = group switch
            {
                SlotGroup.Back => _back,
                SlotGroup.Body => _body,
                SlotGroup.ArmL => _armL,
                SlotGroup.ArmR => _armR,
                SlotGroup.Head => _head,
                _ => _front,
            };
            bool inserted = false;
            foreach (var (part, sprite) in list.OrderBy(x => x.Part.Layer))
            {
                if (group == SlotGroup.Head && !inserted && part.Layer > ExpressionLayer) inserted = InsertExpression(parent);
                parent.AddChild(sprite);
            }
            if (group == SlotGroup.Head && !inserted) InsertExpression(parent);
        }

        _expression = null;
        SetExpression(null);
    }

    /// <summary>Add the face overlay sprite to <paramref name="head"/>; returns true (always present, even if unused).</summary>
    private bool InsertExpression(Node2D head)
    {
        _expressionSprite = new Sprite2D { Centered = false, Position = HeadOrigin, Visible = false, Name = "Expression" };
        head.AddChild(_expressionSprite);
        return true;
    }

    public Emotion? CurrentExpression => _expression;

    public static string ExpressionName(Emotion e) => e.ToString().ToLowerInvariant();

    public bool HasExpression(Emotion e) => _pack.Expressions.ContainsKey(ExpressionName(e));

    /// <summary>Show a face overlay, or null for the character's own eyes, brows and mouth.</summary>
    public void SetExpression(Emotion? expression)
    {
        _expression = expression;
        if (_expressionSprite == null) return;
        bool show = expression != null && HasExpression(expression.Value);
        _expressionSprite.Visible = show;
        if (show) _expressionSprite.Texture = _art.Expression(_pack, ExpressionName(expression!.Value), _colors);
        foreach (var s in _faceSprites) s.Visible = !show;
    }

    public bool ArmsVisible
    {
        get => _armL.Visible;
        set
        {
            _armL.Visible = value;
            _armR.Visible = value;
        }
    }

    public void Apply(Pose p)
    {
        foreach (var n in new[] { _back, _body })
        {
            n.Position = p.Body;
            n.Scale = new Vector2(p.ScaleX, p.ScaleY);
            n.RotationDegrees = p.BodyTilt;
        }
        _armL.Position = ArmLBase + p.Body;
        _armR.Position = ArmRBase + p.Body;
        _armL.RotationDegrees = p.ArmL + p.BodyTilt;
        _armR.RotationDegrees = p.ArmR + p.BodyTilt;
        _head.Position = NeckOffset + p.Body + p.Head;
        _head.RotationDegrees = p.BodyTilt + p.HeadTilt;
        RotationDegrees = p.RigTilt;
        Scale = new Vector2(p.RigScaleX, p.RigScaleY);

        // Blink: squash the eye sprites toward the eye line, so it needs no extra art.
        float open = Math.Clamp(p.EyeOpen, 0.06f, 1f);
        float eyeLine = _pack.FaceAnchor.Y;
        foreach (var s in _eyeSprites)
        {
            s.Scale = new Vector2(1, open);
            s.Position = new Vector2(HeadOrigin.X, HeadOrigin.Y + eyeLine * (1 - open));
        }
    }

    /// <summary>Bounding box in rig space at scale 1 (feet at the origin).</summary>
    public Rect2 LocalBounds => new(-_pack.Width * 0.29f, -_pack.Origin.Y + 8, _pack.Width * 0.58f, _pack.Origin.Y - 8);

    /// <summary>True for points on the head rather than the body, in rig space at scale 1.</summary>
    public bool IsHeadPoint(Vector2 rigLocal) => rigLocal.Y < NeckOffset.Y + 18f;

    /// <summary>Top of the bounding box in rig space, where bubbles and emotes are anchored.</summary>
    public float HeadTop => LocalBounds.Position.Y;

    private static void Clear(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }
}
