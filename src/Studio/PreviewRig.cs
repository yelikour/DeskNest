using DeskNest.Art;
using DeskNest.Core;
using DeskNest.Pet;
using Godot;

namespace DeskNest.Studio;

/// <summary>A live, breathing character in the studio. Click it for a little wave.</summary>
public sealed partial class PreviewRig : SubViewportContainer
{
    private readonly CharacterRig _rig;
    private readonly PackLoader _art;
    private readonly PetAnimState _anim = new();
    private double _t;
    private Act? _act;
    private double _actAt;
    private double _nextBlink = 2;
    private double _nextIdle = 5;
    private double _expressionUntil;

    public PreviewRig(PackLoader art, ArtPack pack, Vector2 size)
    {
        _art = art;
        CustomMinimumSize = size;
        Stretch = true;
        MouseFilter = MouseFilterEnum.Stop;
        var vp = new SubViewport
        {
            TransparentBg = true,
            Size = new Vector2I((int)size.X, (int)size.Y),
            Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.LinearWithMipmaps,
        };
        AddChild(vp);
        _rig = new CharacterRig(art, pack);
        vp.AddChild(_rig);
        _rig.Position = new Vector2(size.X / 2, size.Y - 24);
        _rig.Scale = new Vector2(1.2f, 1.2f);
        GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                _anim.Squash = 1;
                PlayAct(Act.Wave);
                Express(Emotion.Happy, 1.6);
                AcceptEvent();
            }
        };
    }

    public void SetLook(IReadOnlyDictionary<Slot, string> slots, OcColors colors, Catalog catalog) =>
        _rig.SetLook(slots, colors, catalog);

    public void Express(Emotion e, double seconds = 1.8)
    {
        _rig.SetExpression(e);
        _expressionUntil = _t + seconds;
    }


    public void PlayAct(Act a)
    {
        _act = a;
        _actAt = _t;
    }

    public override void _Process(double delta)
    {
        _t += delta;
        _anim.Now = _t;
        if (_t >= _nextBlink)
        {
            _anim.BlinkUntil = _t + 0.12;
            _nextBlink = _t + 2.4 + Random.Shared.NextDouble() * 3;
        }
        if (_act != null && _t - _actAt > PetAnimator.Duration(_act.Value)) _act = null;
        if (_t >= _expressionUntil && _rig.CurrentExpression != null) _rig.SetExpression(null);
        if (_t >= _nextIdle)
        {
            _nextIdle = _t + 9 + Random.Shared.NextDouble() * 14;
            PlayAct((Act)Random.Shared.Next(0, 2));
        }
        _anim.Act = _act;
        _anim.Squash = MathF.Max(0, _anim.Squash - (float)delta * 5.5f);
        _rig.Apply(PetAnimator.Evaluate(_anim, false));
    }

    /// <summary>Export what is shown as a PNG (used by "save a picture").</summary>
    public Image Capture()
    {
        var vp = GetChild<SubViewport>(0);
        return vp.GetTexture().GetImage();
    }

}
