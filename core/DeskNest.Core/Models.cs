using System.Text.Json.Serialization;

namespace DeskNest.Core;

/// <summary>Item rarity. Higher is rarer.</summary>
public enum Rarity { N, R, S, SS }

/// <summary>Visual slot a wearable part occupies.</summary>
public enum Slot
{
    Body, ArmL, ArmR,
    Face, Eyes, Brows, Mouth, Blush,
    HairBack, HairFront, Sidelocks, Ahoge,
    Ears, Hat, Glasses, HairAccessory,
    Tops, Sleeves, Bottoms, Shoes,
    Tail, Wings, Halo,
    Custom,
}

/// <summary>Bone a slot is attached to. Drives draw order and animation.</summary>
public enum SlotGroup { Back, Body, ArmL, ArmR, Head, Front }

public enum Category { Base, Hair, Face, Outfit, Headwear, Back, Custom }

/// <summary>Colour channel that tints a part.</summary>
public enum TintChannel { None, Skin, Hair, Eye, Accent }

public enum ItemSource { Starter, Gacha, Craft, Reward, Custom }

/// <summary>Which build is running. The demo cuts content so that the full game has somewhere to go.</summary>
public enum Edition { Full, Demo }

/// <summary>Desktop placement mode.</summary>
public enum Mode { Stand, Row, Corner }

/// <summary>Personality axes, each 0..100.</summary>
public enum Trait { Energy, Affection, Curiosity, Shyness, Mischief }

/// <summary>Unlockable idle acts (little performances).</summary>
public enum Act { Wave, Jump, Dance, Spin, Sing, Stretch }

/// <summary>Unlockable expressions.</summary>
public enum Emotion { Happy, Smile, Wink, Shy, Angry, Sad, Surprise, Confused, Proud, Sleepy, Dizzy, Starstruck }

public enum Locale { ZhCN, ZhTW, En, Ja, Ko }

/// <summary>A 2D point in art-pack sprite space.</summary>
public readonly record struct Pt(float X, float Y)
{
    public Pt MirrorX(float centerX) => new(2 * centerX - X, Y);
}

public sealed class Palettes
{
    public List<string> Skin { get; set; } = [];
    public List<string> Hair { get; set; } = [];
    public List<string> Eye { get; set; } = [];
    public List<string> Accent { get; set; } = [];

    public IReadOnlyList<string> Of(TintChannel c) => c switch
    {
        TintChannel.Skin => Skin,
        TintChannel.Hair => Hair,
        TintChannel.Eye => Eye,
        TintChannel.Accent => Accent,
        _ => [],
    };
}

/// <summary>One wearable piece as declared by an art pack (or uploaded by the user).</summary>
public sealed class PartDef
{
    /// <summary>Pack-local name, e.g. "hair-front/bob". Becomes part of the global id.</summary>
    public required string Name { get; init; }
    public Slot Slot { get; init; }
    /// <summary>File relative to the pack root (.svg or .png).</summary>
    public required string File { get; init; }
    public Rarity Rarity { get; init; } = Rarity.N;
    public TintChannel Tint { get; init; } = TintChannel.None;
    /// <summary>Optional grayscale shading map whose alpha marks the tintable area (png parts).</summary>
    public string? TintMask { get; init; }
    /// <summary>Draw order inside the slot group; higher draws on top.</summary>
    public int Layer { get; init; }
    /// <summary>Equipped on newly created characters.</summary>
    public bool Starter { get; init; }
    /// <summary>Set / theme tag for the collection book.</summary>
    public string? Set { get; init; }
    public ItemSource Source { get; init; } = ItemSource.Gacha;

    [JsonIgnore] public string PackId { get; internal set; } = "";
    [JsonIgnore] public string Id => $"{PackId}:{Name}";
    [JsonIgnore] public string NameKey => "part." + Name.Replace('/', '.');
    [JsonIgnore] public Category Category => Catalog.CategoryOf(Slot);
    [JsonIgnore] public SlotGroup Group => Catalog.GroupOf(Slot);
    [JsonIgnore] public string Dir => Name.Contains('/') ? Name[..Name.LastIndexOf('/')] : "";
    [JsonIgnore] public string Leaf => Name.Contains('/') ? Name[(Name.LastIndexOf('/') + 1)..] : Name;
}

/// <summary>Manifest of a drop-in art pack (pack.json).</summary>
public sealed class ArtPack
{
    public int Format { get; set; } = 1;
    public required string Id { get; set; }
    public required string Name { get; set; }
    public string Version { get; set; } = "0.0.0";
    public string? Author { get; set; }
    public string License { get; set; } = "CC0-1.0";
    public int Width { get; set; } = 256;
    public int Height { get; set; } = 256;
    /// <summary>Where the feet touch the ground, in sprite space.</summary>
    public Pt Origin { get; set; } = new(128, 240);
    /// <summary>Centre of the face, where expression overlays are placed.</summary>
    public Pt FaceAnchor { get; set; } = new(128, 92);
    /// <summary>Neck joint used for head bob / tilt.</summary>
    public Pt Neck { get; set; } = new(128, 142);
    public Dictionary<Slot, Pt> Pivots { get; set; } = [];
    public Palettes Palettes { get; set; } = new();
    /// <summary>Named prop sprites (desk, laptop, sign...).</summary>
    public Dictionary<string, string> Props { get; set; } = [];
    /// <summary>expression id -> file (face overlay drawn over the base face).</summary>
    public Dictionary<string, string> Expressions { get; set; } = [];
    /// <summary>emote id -> file (floating icons like hearts, zzz).</summary>
    public Dictionary<string, string> Emotes { get; set; } = [];
    public List<PartDef> Parts { get; set; } = [];
}

public sealed class OcColors
{
    public int Skin { get; set; }
    public int Hair { get; set; }
    public int Eye { get; set; }
    public int Accent { get; set; }
}

/// <summary>Player defined "setting cards": text variables substituted into dialogue.</summary>
public sealed class TopicFields
{
    /// <summary>How the character refers to itself (我 / I).</summary>
    public string Claim { get; set; } = "";
    public string Prefix { get; set; } = "";
    public string Suffix { get; set; } = "";
    /// <summary>How the character calls the player.</summary>
    public string UserCall { get; set; } = "";
    public string Persona { get; set; } = "";
}

/// <summary>A character living on the desktop.</summary>
public sealed class Oc
{
    public required string Id { get; set; }
    public string Name { get; set; } = "";
    public Dictionary<Slot, string> Slots { get; set; } = [];
    public OcColors Colors { get; set; } = new();
    public int Level { get; set; } = 1;
    public int Exp { get; set; }
    /// <summary>0..1000.</summary>
    public int Friendship { get; set; }
    public Dictionary<Trait, int> Traits { get; set; } = [];
    public bool Active { get; set; } = true;
    public Mode Mode { get; set; } = Mode.Stand;
    /// <summary>Horizontal position, 0..1 along the ground line.</summary>
    public float X { get; set; } = 0.5f;
    /// <summary>Scale multiplier 0.5 .. 2.</summary>
    public float Size { get; set; } = 1f;
    /// <summary>1 = faces right, -1 = faces left.</summary>
    public int Facing { get; set; } = 1;
    /// <summary>Index of the display this character lives on.</summary>
    public int Screen { get; set; }
    public List<Act> UnlockedActs { get; set; } = [];
    public List<Emotion> UnlockedExpressions { get; set; } = [];
    public TopicFields Topic { get; set; } = new();
    public long CreatedAt { get; set; }
    public long Pets { get; set; }
    public long Keystrokes { get; set; }
    public long Fed { get; set; }
    /// <summary>Timestamp of the last pat / feed (ms). Drives the "lonely" mood.</summary>
    public long LastInteractAt { get; set; }
    /// <summary>Day (yyyy-MM-dd) of the last counted pat, for the daily cap.</summary>
    public string PetDay { get; set; } = "";
    public int PetsToday { get; set; }

    public int TraitValue(Trait t) => Traits.GetValueOrDefault(t, 50);
    [JsonIgnore] public int Rerolls { get; set; }
}

public sealed class Currencies
{
    public long Coins { get; set; }
    public int Gems { get; set; }
    public int SkillPoints { get; set; }
    public int Shards { get; set; }
    public int Treats { get; set; }
    /// <summary>Fractional coins below one unit (kept so idle drip adds up).</summary>
    public float CoinFraction { get; set; }
}

public sealed class Settings
{
    public Locale Locale { get; set; } = Locale.ZhCN;
    public bool LaunchAtLogin { get; set; }
    public bool AlwaysOnTop { get; set; } = true;
    /// <summary>'primary' or 'all' displays.</summary>
    public string Displays { get; set; } = "primary";
    public bool Mute { get; set; }
    /// <summary>The synthesised lo-fi loop; off when the player wants a quiet desktop.</summary>
    public bool Music { get; set; } = true;
    public float Opacity { get; set; } = 1f;
    public bool ReduceMotion { get; set; }
    public int OfflineCapHours { get; set; } = 8;
    public bool KeystrokeSync { get; set; } = true;
    /// <summary>0 small, 1 medium, 2 large.</summary>
    public int FontSize { get; set; } = 1;
    public bool ShowKeystrokeCounter { get; set; } = true;
    public int MaxFps { get; set; } = 60;
    public bool ConfirmQuit { get; set; } = true;
    public bool ShowInTaskbar { get; set; }
}

public sealed class InspirationRecord
{
    public required string Id { get; set; }
    public required string OcId { get; set; }
    public long At { get; set; }
    public int Option { get; set; }
}

/// <summary>A character shared by a friend, visiting your desktop.</summary>
public sealed class VisitCard
{
    public int Format { get; set; } = 1;
    public string Name { get; set; } = "";
    public string Message { get; set; } = "";
    public Dictionary<Slot, string> Slots { get; set; } = [];
    /// <summary>Slot -> raw colour, since the visitor may use a different pack.</summary>
    public Dictionary<string, string> SlotColors { get; set; } = [];
    public OcColors Colors { get; set; } = new();
    public Dictionary<Trait, int> Traits { get; set; } = [];
    public int Level { get; set; } = 1;
    public string PackId { get; set; } = "";
    public long ExportedAt { get; set; }
}

public sealed class GuestVisit
{
    public VisitCard Card { get; set; } = new();
    public long ArrivedAt { get; set; }
    /// <summary>Seconds the guest stays.</summary>
    public int Duration { get; set; } = 3600;
}

public sealed class Stats
{
    public long TotalKeystrokes { get; set; }
    public long TotalPets { get; set; }
    public long TotalDraws { get; set; }
    public long TotalSynthesis { get; set; }
    public long TotalCoinsEarned { get; set; }
    public long PlaySeconds { get; set; }
    public string DailyGiftDay { get; set; } = "";
    public string KeystrokeDay { get; set; } = "";
    public long KeystrokesToday { get; set; }
    public long BestKeystrokeDay { get; set; }
}

public sealed class PityState
{
    public int SinceS { get; set; }
    public int SinceSS { get; set; }
    public int Total { get; set; }
}

public sealed class FocusSession
{
    public bool Running { get; set; }
    public long EndAt { get; set; }
    public int Minutes { get; set; }
}

/// <summary>Everything that is persisted.</summary>
public sealed class SaveData
{
    public string Format { get; set; } = "desknest-save";
    public int Version { get; set; } = SaveIO.CurrentVersion;
    public long CreatedAt { get; set; }
    public long LastSeen { get; set; }
    public Currencies Currencies { get; set; } = new();
    public List<Oc> Ocs { get; set; } = [];
    /// <summary>item id -> copies owned (equipped ones included).</summary>
    public Dictionary<string, int> Inventory { get; set; } = [];
    /// <summary>Item ids ever obtained.</summary>
    public HashSet<string> Discovered { get; set; } = [];
    public List<InspirationRecord> Inspirations { get; set; } = [];
    public Stats Stats { get; set; } = new();
    public Settings Settings { get; set; } = new();
    public List<GuestVisit> Guests { get; set; } = [];
    public string? SelectedOcId { get; set; }
    public PityState Pity { get; set; } = new();
    public HashSet<string> ClaimedMilestones { get; set; } = [];
    public List<PartDef> CustomParts { get; set; } = [];
    public FocusSession Focus { get; set; } = new();
    public bool TutorialDone { get; set; }
    /// <summary>Pending inspiration per OC (ocId -> inspiration id), shown as a "!" bubble.</summary>
    public Dictionary<string, PendingInspiration> Pending { get; set; } = [];
}

public sealed class PendingInspiration
{
    public required string Id { get; set; }
    public long Since { get; set; }
    public long OcVersion { get; set; }
}

/// <summary>An inspiration card: a short scene with a choice.</summary>
public sealed class InspirationDef
{
    public required string Id { get; init; }
    public int Weight { get; init; } = 10;
    public int CooldownSec { get; init; } = 3600;
    public int MinLevel { get; init; } = 1;
    public int MinFriendship { get; init; }
    /// <summary>Optional real-clock window, "HH:MM-HH:MM".</summary>
    public string? Time { get; init; }
    public List<InspirationOption> Options { get; init; } = [];
    [JsonIgnore] public string TextKey => $"insp.{Id}.text";
    [JsonIgnore] public IEnumerable<string> AllKeys => new[] { TextKey }
        .Concat(Options.SelectMany((o, i) => new[] { $"insp.{Id}.o{i}", $"insp.{Id}.o{i}r" }));
}

public sealed class InspirationOption
{
    public int Exp { get; init; }
    public int Coins { get; init; }
    public int CoinMax { get; init; }
    public int Gems { get; init; }
    public int Treats { get; init; }
    public int Friendship { get; init; }
    public Dictionary<Trait, int> Traits { get; init; } = [];
    /// <summary>Optional item reward by id.</summary>
    public string? Item { get; init; }
}

public enum Mood { Neutral, Happy, Excited, Sleepy, Lonely, Shy, Grumpy, Focus }

/// <summary>Feedback emitted by game operations; the UI turns these into toasts / effects.</summary>
public sealed record GameEvent(EventKind Kind, long Amount = 0, string? ItemId = null, string? OcId = null, string? Text = null, int X = 0, int Y = 0);

public enum EventKind
{
    Coins, Gems, Exp, Treats, Shards, SkillPoints, Item, LevelUp, Friendship, Trait,
    Capsule, Milestone, Expression, Act, DailyGift, Line, FocusDone, Overflow,
}
