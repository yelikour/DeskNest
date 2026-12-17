using DeskNest.Art;
using DeskNest.Core;
using DeskNest.Pet;
using Godot;

namespace DeskNest.Overlay;

/// <summary>Desk and laptop drawn in code when the art pack ships no prop sprites.</summary>
public sealed partial class PropFallback : Node2D
{
    private bool _desk;
    private readonly ArtPack _pack;

    public PropFallback(ArtPack pack, bool desk)
    {
        _pack = pack;
        _desk = desk;
    }

    public override void _Draw()
    {
        float ox = -_pack.Origin.X, oy = -_pack.Origin.Y;
        if (_desk)
        {
            var top = new Rect2(ox, oy + 176, _pack.Width, 10);
            var apron = new Rect2(ox, oy + 184, _pack.Width, 24);
            var wood = new Color("#c98a4b");
            var dark = new Color("#a86a30");
            DrawRect(new Rect2(ox, oy + 182, _pack.Width, 4), dark);
            DrawRect(apron, wood);
            DrawRect(top, wood.Lightened(0.12f));
            DrawRect(new Rect2(ox + 18, oy + 206, 14, 34), dark);
            DrawRect(new Rect2(ox + _pack.Width - 32, oy + 206, 14, 34), dark);
        }
        else
        {
            DrawRect(new Rect2(ox + 80, oy + 138, 96, 44), new Color("#4a4a58"));
            DrawRect(new Rect2(ox + 84, oy + 142, 88, 36), new Color("#6c6c80"));
            DrawCircle(new Vector2(ox + 128, oy + 160), 6, new Color("#9fd3ff"));
            DrawRect(new Rect2(ox + 76, oy + 180, 104, 4), new Color("#35353f"));
        }
    }
}

/// <summary>One character on the overlay: its rig, props, paws, bubble and emote, plus animation state.</summary>
public sealed partial class PetView : Node2D
{
    public string Id = "";
    /// <summary>Set for the player's own characters, null for visiting guests.</summary>
    public Oc? Oc;
    public VisitCard? Guest;
    public OcColors Colors { get; private set; } = new();

    public Mode Mode;
    public float Size = 1f;
    public int Facing = 1;
    /// <summary>Feet position in overlay coordinates.</summary>
    public Vector2 Pos;
    public Vector2 Target;
    public bool Typing;
    public bool Paused;
    public bool Sleeping;
    /// <summary>Corner mode: 0 = hidden behind the screen edge, 1 = leaning out.</summary>
    public double Peek, PeekTarget = 1, NextPeekAt;
    /// <summary>False until the first layout pass, so a new character appears where it belongs instead of walking in from the corner.</summary>
    public bool Placed;
    /// <summary>Width of the overlay this character is shown in, for keeping speech bubbles on screen.</summary>
    public float ViewWidth = 1920;

    public PetAnimState Anim { get; } = new();
    public Act? Act { get; private set; }
    public Emotion? Expression { get; private set; }
    public double ExpressionUntil { get; private set; }
    public double NextBlinkAt { get; set; } = 2.5;
    public double NextIdleAt { get; set; } = 6;
    public double NextActAt { get; set; } = 25;
    /// <summary>Keystrokes seen since the last celebration.</summary>
    public int KeyCount;

    public CharacterRig Rig { get; }
    public Bubble Bubble { get; }
    public HandView Hands { get; }

    private readonly Sprite2D? _desk, _laptop;
    private readonly PropFallback? _deskFallback, _laptopFallback;
    private readonly Sprite2D? _emote;
    private readonly PackLoader _art;
    private readonly ArtPack _pack;
    private double _emoteStarted = -100;
    private double _emoteSeconds;
    private bool _walking;

    public PetView(PackLoader art, ArtPack pack, Font font, int fontSize)
    {
        _art = art;
        _pack = pack;

        Rig = new CharacterRig(art, pack);
        AddChild(Rig);

        Vector2 origin = new(-pack.Origin.X, -pack.Origin.Y);
        if (pack.Props.ContainsKey("desk"))
        {
            _desk = new Sprite2D { Texture = art.Prop(pack, "desk"), Centered = false, Position = origin, Visible = false, ZIndex = 10 };
            AddChild(_desk);
        }
        else AddChild(_deskFallback = new PropFallback(pack, true) { Visible = false, ZIndex = 10 });

        if (pack.Props.ContainsKey("laptop"))
        {
            _laptop = new Sprite2D { Texture = art.Prop(pack, "laptop"), Centered = false, Position = origin, Visible = false, ZIndex = 11 };
            AddChild(_laptop);
        }
        else AddChild(_laptopFallback = new PropFallback(pack, false) { Visible = false, ZIndex = 11 });

        Hands = new HandView { Visible = false, ZIndex = 20 };
        AddChild(Hands);

        if (pack.Emotes.Count > 0)
        {
            _emote = new Sprite2D { Visible = false, ZIndex = 40, Position = new Vector2(56, -230) };
            AddChild(_emote);
        }

        Bubble = new Bubble(font, fontSize);
        AddChild(Bubble);
    }

    public bool IsGuest => Guest != null;

    public void SetLook(IReadOnlyDictionary<Slot, string> slots, OcColors colors, Catalog catalog)
    {
        Colors = colors;
        Rig.SetLook(slots, colors, catalog);
        var pal = packPalette(colors);
        Hands.Skin = pal.Skin;
        Hands.Outline = pal.Skin.Darkened(0.28f);
        Hands.Refresh();
    }

    private (Color Skin, Color Hair) packPalette(OcColors c)
    {
        Color Pick(IReadOnlyList<string> l, int i) => l.Count == 0 ? new Color("#8a8a8a") : Color.FromHtml(l[Math.Clamp(i, 0, l.Count - 1)]);
        return (Pick(_pack.Palettes.Skin, c.Skin), Pick(_pack.Palettes.Hair, c.Hair));
    }

    /// <summary>Show the desk, laptop and paws (row mode) or the character's own arms.</summary>
    public void SetRowProps(bool row)
    {
        Rig.ArmsVisible = !row;
        Hands.Visible = row;
        Typing = row;
        if (_desk != null) _desk.Visible = row; else _deskFallback!.Visible = row;
        if (_laptop != null) _laptop.Visible = row; else _laptopFallback!.Visible = row;
    }

    public Rect2 Bounds
    {
        get
        {
            var b = Rig.LocalBounds;
            return new Rect2(Pos + b.Position * Size, b.Size * Size);
        }
    }

    public bool HitTest(Vector2 point) => Bounds.HasPoint(point);

    /// <summary>Where a pat lands (the face) or a poke (the chest).</summary>
    public Vector2 TouchPoint(bool head) => Pos + new Vector2(0, head ? Rig.HeadTop * 0.72f : Rig.HeadTop + 64f) * Size;

    public bool IsHead(Vector2 point) => Rig.IsHeadPoint((point - Pos) / Size);

    public void Say(string text, double seconds) => Bubble.ShowText(text, Anim.Now, seconds);

    public void HideBubble() => Bubble.HideNow();

    public void Express(Emotion e, double seconds)
    {
        if (!Rig.HasExpression(e)) return;
        Expression = e;
        ExpressionUntil = Anim.Now + seconds;
        Rig.SetExpression(e);
    }

    public void PlayAct(Act a)
    {
        Act = a;
        Anim.ActStart = Anim.Now;
    }

    public void Bounce() => Anim.Squash = 1f;

    /// <summary>A key was pressed on the left (true) or right half of the keyboard.</summary>
    public void Strike(bool left)
    {
        if (left) { Anim.LastKeyL = Anim.Now; Hands.StrikeL = 1; }
        else { Anim.LastKeyR = Anim.Now; Hands.StrikeR = 1; }
        Hands.Refresh();
    }

    public void ShowEmote(string id, double seconds)
    {
        if (_emote == null || !_pack.Emotes.ContainsKey(id)) return;
        _emote.Texture = _art.Emote(_pack, id);
        _emote.Visible = true;
        _emote.Modulate = new Color(1, 1, 1);
        _emoteStarted = Anim.Now;
        _emoteSeconds = seconds;
    }

    public void Advance(double dt, bool reduceMotion, Random rng)
    {
        double now = Anim.Now + dt;
        Anim.Now = now;

        if (!Placed)
        {
            Pos = Target;
            Placed = true;
        }
        else if (!Paused)
        {
            var d = Target - Pos;
            float dist = d.Length();
            if (dist > 0.5f)
            {
                float step = MathF.Min(dist, 240f * Size * (float)dt);
                Pos += d / dist * step;
                _walking = Mode == Mode.Stand;
                if (_walking && Math.Abs(d.X) > 3) Facing = d.X > 0 ? 1 : -1;
            }
            else
            {
                _walking = false;
                Pos = Target;
            }
        }
        else _walking = false;

        Anim.Walking = _walking;
        Anim.Typing = Typing;
        Anim.Sleeping = Sleeping;
        Anim.Act = Act;
        if (Act != null && now - Anim.ActStart > PetAnimator.Duration(Act.Value)) Act = null;
        if (Expression != null && now >= ExpressionUntil)
        {
            Expression = null;
            Rig.SetExpression(null);
        }
        if (now >= NextBlinkAt)
        {
            Anim.BlinkUntil = now + 0.12;
            NextBlinkAt = now + 2.4 + rng.NextDouble() * 3.4;
        }
        Anim.Squash = MathF.Max(0, Anim.Squash - (float)dt * 5.5f);
        Peek += (PeekTarget - Peek) * Math.Min(1.0, dt * 1.2);

        var pose = PetAnimator.Evaluate(Anim, reduceMotion);
        Rig.Apply(pose);
        Rig.Position = new Vector2(0, pose.RigY);
        Rig.Scale = new Vector2(pose.RigScaleX * Facing, pose.RigScaleY);
        Scale = new Vector2(Size, Size);
        Position = Pos;

        if (Hands.Visible)
        {
            float l = MathF.Max(0, Hands.StrikeL - (float)dt * 11), r = MathF.Max(0, Hands.StrikeR - (float)dt * 11);
            if (l != Hands.StrikeL || r != Hands.StrikeR)
            {
                Hands.StrikeL = l;
                Hands.StrikeR = r;
                Hands.Refresh();
            }
        }

        if (Bubble.Visible)
        {
            if (now >= Bubble.HideAt) Bubble.HideNow();
            else Bubble.Follow(new Vector2(Pos.X, Pos.Y + Rig.HeadTop * Size + pose.RigY * Size), viewWidth: ViewWidth);
        }

        if (_emote != null && _emote.Visible)
        {
            double age = now - _emoteStarted;
            if (age >= _emoteSeconds) _emote.Visible = false;
            else
            {
                float k = (float)(age / _emoteSeconds);
                _emote.Position = new Vector2(58, Rig.HeadTop - 6 - 26 * k);
                _emote.Modulate = new Color(1, 1, 1, k < 0.75f ? 1 : 1 - (k - 0.75f) / 0.25f);
            }
        }
    }
}
