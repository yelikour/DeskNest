using DeskNest.Pet;

namespace DeskNest.Overlay;

public sealed partial class PetView
{
    /// <summary>Stand mode: horizontal offset (px) from the saved position that the character wanders around.</summary>
    public float WanderTarget;
    public double NextWanderAt;
    public double NextExclaimAt;
    /// <summary>Guests stand here (0..1 of the overlay width).</summary>
    public float GuestX = 0.5f;
}
