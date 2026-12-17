namespace DeskNest.Core;

/// <summary>All tuning numbers in one place.</summary>
public static class Balance
{
    public const int MaxLevel = 60;

    // ---- demo build -----------------------------------------------------------------------
    /// <summary>Demo buddies stop levelling here. The save carries over, so upgrading to the full game loses nothing.</summary>
    public const int DemoMaxLevel = 12;
    public const int DemoMaxOcs = 4;
    /// <summary>The capsule machine hands out the two lower rarities in the demo; S and SS wait for the full game.</summary>
    public static bool AvailableInDemo(PartDef part) => part.Source != ItemSource.Gacha || part.Rarity <= Rarity.R;

    public static int ExpToNext(int level) => 40 + 20 * (level - 1);

    // ---- idle income -------------------------------------------------------------
    /// <summary>Coins per second for one level-1 character at zero friendship (72 / hour).</summary>
    public const double IdleCoinsPerSec = 0.02;

    public static double IdleMultiplier(Oc oc) => (1 + 0.08 * (oc.Level - 1)) * (1 + oc.Friendship / 1000.0);

    /// <summary>Offline characters earn at this fraction of the online rate.</summary>
    public const double OfflineEfficiency = 0.5;

    // ---- keystrokes --------------------------------------------------------------
    public const double KeystrokeDropChance = 0.04;
    public static readonly (int Coins, int Weight)[] KeystrokeDrops = [(1, 850), (3, 120), (10, 25), (50, 5)];
    public const int KeystrokesPerExpTick = 100;
    public const int ExpPerKeystrokeTick = 3;

    // ---- hands-on interaction ----------------------------------------------------
    public const int PatFriendship = 3;
    public const int PatExp = 2;
    public const int PatDailyCap = 30;
    public const int StrokeFriendship = 1;
    public const int StrokeDailyCap = 20;
    public const int PokeFriendship = 1;
    public const int PokeExp = 1;
    public const int FeedExp = 20;
    public const int FeedFriendship = 5;

    // ---- capsule machine ---------------------------------------------------------
    public const int CapsuleCost = 100;
    public const int CapsuleTenCost = 900;
    public static readonly (Rarity Rarity, double Rate)[] Rates =
    [
        (Rarity.N, 0.80),
        (Rarity.R, 0.16),
        (Rarity.S, 0.034),
        (Rarity.SS, 0.006),
    ];
    /// <summary>A pull at or beyond this count is guaranteed S or better.</summary>
    public const int PityS = 50;
    /// <summary>A pull at or beyond this count is guaranteed SS.</summary>
    public const int PitySS = 150;

    public static int DismantleShards(Rarity r) => r switch
    {
        Rarity.N => 1,
        Rarity.R => 4,
        Rarity.S => 15,
        _ => 60,
    };

    public static int CraftCost(Rarity r) => r switch
    {
        Rarity.N => 5,
        Rarity.R => 20,
        Rarity.S => 80,
        _ => 300,
    };

    // ---- collection milestones ---------------------------------------------------
    public const int MilestoneStep = 10;
    public const int MilestoneGems = 2;

    // ---- daily gift & focus ------------------------------------------------------
    public const int DailyGiftCoins = 120;
    public const int DailyGiftGems = 1;
    public const int DailyGiftTreats = 1;
    public const int FocusCoinsPerMinute = 6;
    public const int FocusExpPerMinute = 2;

    // ---- inspirations ------------------------------------------------------------
    /// <summary>Seconds until the next inspiration may appear: a random draw in this range, then scaled by curiosity.</summary>
    public static readonly int[] InspirationIntervalSec = [1500, 4200];
    public const int InspirationExpireSec = 180;

    public const int MaxActiveOcs = 12;
    public const int MaxOcs = 40;

    public static readonly Slot[] RequiredSlots = [Slot.Body, Slot.Face, Slot.Eyes, Slot.Mouth];

    public static int StarterCoins => 300;
}

public interface IClock
{
    long NowMs { get; }
    /// <summary>Local wall-clock time, used for day boundaries and time-of-day windows.</summary>
    DateTime NowLocal { get; }
}

public sealed class SystemClock : IClock
{
    public long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public DateTime NowLocal => DateTime.Now;
}

/// <summary>Controllable clock for tests.</summary>
public sealed class FakeClock(long startMs = 1_700_000_000_000) : IClock
{
    private long _ms = startMs;
    public long NowMs => _ms;
    public DateTime NowLocal { get; set; } = new(2026, 12, 16, 14, 0, 0);
    public void Advance(TimeSpan t) => _ms += (long)t.TotalMilliseconds;
    public void AdvanceMs(long ms) => _ms += ms;
    public void AdvanceDays(int d) { _ms += d * 86_400_000L; NowLocal = NowLocal.AddDays(d); }
}
