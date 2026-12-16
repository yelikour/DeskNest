using Godot;

namespace DeskNest.Pet;

/// <summary>Bone transforms for one frame, produced by <see cref="PetAnimator"/> and applied by <see cref="CharacterRig"/>.</summary>
public struct Pose
{
    /// <summary>Offset of the torso (and everything riding on it).</summary>
    public Vector2 Body;
    /// <summary>Torso squash and stretch, around the feet.</summary>
    public float ScaleX, ScaleY;
    public float BodyTilt;
    /// <summary>Head rotation around the neck and an extra offset.</summary>
    public float HeadTilt;
    public Vector2 Head;
    /// <summary>Arm angles in degrees. 0 hangs down, positive swings toward the viewer's left.</summary>
    public float ArmL, ArmR;
    /// <summary>Whole-body hop, lean and scale (used by walking and acts).</summary>
    public float RigY;
    public float RigTilt;
    public float RigScaleX, RigScaleY;
    /// <summary>1 = eyes open, 0 = closed.</summary>
    public float EyeOpen;

    public static Pose Identity => new()
    {
        ScaleX = 1, ScaleY = 1, RigScaleX = 1, RigScaleY = 1, EyeOpen = 1,
    };
}
