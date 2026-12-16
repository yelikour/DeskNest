namespace DeskNest.Core;

public sealed record ActDef(Act Id, int Cost, int MinIntervalSec);

public sealed record ExpressionDef(Emotion Id, int Cost, bool Starter);

/// <summary>
/// Static slot metadata plus the merged index of every loaded art pack and custom part.
/// </summary>
public sealed class Catalog
{
    public static readonly Slot[] AllSlots = Enum.GetValues<Slot>();
    public static readonly Trait[] AllTraits = Enum.GetValues<Trait>();
    public static readonly Rarity[] Rarities = [Rarity.N, Rarity.R, Rarity.S, Rarity.SS];

    public static readonly (Category Id, Slot[] Slots)[] Categories =
    [
        (Category.Base, [Slot.Body, Slot.Face]),
        (Category.Hair, [Slot.HairBack, Slot.HairFront, Slot.Sidelocks, Slot.Ahoge]),
        (Category.Face, [Slot.Eyes, Slot.Brows, Slot.Mouth, Slot.Blush]),
        (Category.Outfit, [Slot.Tops, Slot.Sleeves, Slot.Bottoms, Slot.Shoes]),
        (Category.Headwear, [Slot.Ears, Slot.Hat, Slot.Glasses, Slot.HairAccessory]),
        (Category.Back, [Slot.Tail, Slot.Wings, Slot.Halo]),
        (Category.Custom, [Slot.Custom]),
    ];

    public static readonly ActDef[] Acts =
    [
        new(Act.Wave, 0, 45),
        new(Act.Jump, 0, 70),
        new(Act.Stretch, 1, 90),
        new(Act.Spin, 1, 100),
        new(Act.Dance, 1, 120),
        new(Act.Sing, 2, 150),
    ];

    public static readonly ExpressionDef[] Expressions =
    [
        new(Emotion.Happy, 0, true),
        new(Emotion.Smile, 0, true),
        new(Emotion.Surprise, 0, true),
        new(Emotion.Wink, 1, false),
        new(Emotion.Shy, 1, false),
        new(Emotion.Proud, 1, false),
        new(Emotion.Sad, 2, false),
        new(Emotion.Angry, 2, false),
        new(Emotion.Confused, 2, false),
        new(Emotion.Sleepy, 3, false),
        new(Emotion.Dizzy, 3, false),
        new(Emotion.Starstruck, 4, false),
    ];

    public static SlotGroup GroupOf(Slot slot) => slot switch
    {
        Slot.Tail or Slot.Wings or Slot.HairBack => SlotGroup.Back,
        Slot.ArmL or Slot.Sleeves => SlotGroup.ArmL,
        Slot.ArmR => SlotGroup.ArmR,
        Slot.Face or Slot.Eyes or Slot.Brows or Slot.Mouth or Slot.Blush
            or Slot.HairFront or Slot.Sidelocks or Slot.Ahoge or Slot.Ears or Slot.Hat
            or Slot.Glasses or Slot.HairAccessory => SlotGroup.Head,
        Slot.Halo or Slot.Custom => SlotGroup.Front,
        _ => SlotGroup.Body,
    };

    public static Category CategoryOf(Slot slot)
    {
        foreach (var c in Categories)
            if (Array.IndexOf(c.Slots, slot) >= 0) return c.Id;
        return Category.Custom;
    }

    public static string SlotKey(Slot slot) => "slot." + ToCamel(slot.ToString());

    public static string CategoryKey(Category c) => "category." + ToCamel(c.ToString());

    public static string TraitKey(Trait t) => "trait." + ToCamel(t.ToString());

    public static string ModeKey(Mode m) => "mode." + ToCamel(m.ToString());

    public static string ActKey(Act a) => "act." + ToCamel(a.ToString());

    public static string ExpressionKey(Emotion e) => "expr." + ToCamel(e.ToString());

    public static string RarityKey(Rarity r) => "rarity." + r;

    public static string ToCamel(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    // ---- instance state ----------------------------------------------------------

    public IReadOnlyList<ArtPack> Packs { get; }
    /// <summary>The pack that defines sprite space and palettes (first loaded).</summary>
    public ArtPack Base => Packs[0];
    public IReadOnlyDictionary<string, PartDef> Parts { get; }
    public IReadOnlyDictionary<Slot, IReadOnlyList<PartDef>> BySlot { get; }
    /// <summary>Parts that can come out of the capsule machine.</summary>
    public IReadOnlyList<PartDef> GachaPool { get; }
    public IReadOnlyList<PartDef> StarterParts { get; }
    public Palettes Palettes => Base.Palettes;

    public Catalog(IReadOnlyList<ArtPack> packs, IEnumerable<PartDef>? customParts = null)
    {
        if (packs.Count == 0) throw new ArgumentException("At least one art pack is required.", nameof(packs));
        Packs = packs;

        var all = new Dictionary<string, PartDef>(StringComparer.Ordinal);
        foreach (var pack in packs)
        {
            foreach (var p in pack.Parts)
            {
                p.PackId = pack.Id;
                if (!all.TryAdd(p.Id, p))
                    throw new InvalidOperationException($"Duplicate part id '{p.Id}' in pack '{pack.Id}'.");
            }
        }
        foreach (var p in customParts ?? [])
        {
            p.PackId = "custom";
            if (!all.TryAdd(p.Id, p))
                throw new InvalidOperationException($"Duplicate custom part id '{p.Id}'.");
        }

        Parts = all;
        BySlot = AllSlots.ToDictionary(s => s, s => (IReadOnlyList<PartDef>)all.Values.Where(p => p.Slot == s).OrderBy(p => p.Layer).ToList());
        GachaPool = all.Values.Where(p => p.Source == ItemSource.Gacha).OrderBy(p => p.Id).ToList();
        StarterParts = all.Values.Where(p => p.Starter).OrderBy(p => p.Layer).ToList();
    }

    public PartDef? Find(string? id) => id != null && Parts.TryGetValue(id, out var p) ? p : null;

    public PartDef? StarterFor(Slot slot) => StarterParts.FirstOrDefault(p => p.Slot == slot);

    /// <summary>Starter look used by freshly created characters.</summary>
    public Dictionary<Slot, string> StarterLook()
    {
        var look = new Dictionary<Slot, string>();
        foreach (var s in AllSlots)
            if (StarterFor(s) is { } p) look[s] = p.Id;
        return look;
    }

    public OcColors ResolveColors(OcColors c)
    {
        int Clamp(int i, int n) => n == 0 ? 0 : Math.Clamp(i, 0, n - 1);
        return new OcColors
        {
            Skin = Clamp(c.Skin, Palettes.Skin.Count),
            Hair = Clamp(c.Hair, Palettes.Hair.Count),
            Eye = Clamp(c.Eye, Palettes.Eye.Count),
            Accent = Clamp(c.Accent, Palettes.Accent.Count),
        };
    }
}
