using System.Text.Json;
using DeskNest.Core;
using Xunit;

namespace DeskNest.Tests;

public class InspirationTests
{
    private static InspirationDef Def(string id = "t", string? time = null, int cooldown = 5400, int minLevel = 1, int minFriendship = 0) => new()
    {
        Id = id,
        Weight = 10,
        CooldownSec = cooldown,
        MinLevel = minLevel,
        MinFriendship = minFriendship,
        Time = time,
        Options =
        [
            new() { Exp = 10, Friendship = 3, Treats = 1, Traits = new Dictionary<Trait, int> { [Trait.Curiosity] = 4 } },
            new() { Exp = 5, Coins = 2, CoinMax = 8 },
        ],
    };

    /// <summary>Let one second pass: the clock moves and the simulation is ticked once.</summary>
    private static void Run(GameState state, int seconds)
    {
        var clock = (FakeClock)state.Clock;
        for (int i = 0; i < seconds; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            state.Tick(1);
        }
    }

    /// <summary>Let seconds pass until an inspiration is waiting; returns how many it took, or -1.</summary>
    private static int WaitFor(GameState state, string ocId, int maxSeconds)
    {
        var clock = (FakeClock)state.Clock;
        for (int second = 1; second <= maxSeconds; second++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            state.Tick(1);
            if (state.HasPendingInspiration(ocId)) return second;
        }
        return -1;
    }

    [Theory]
    [InlineData("10:00", "08:00-12:00", true)]
    [InlineData("08:00", "08:00-12:00", true)]
    [InlineData("07:59", "08:00-12:00", false)]
    [InlineData("12:00", "08:00-12:00", false)]
    [InlineData("23:30", "21:00-23:59", true)]
    [InlineData("02:00", "22:00-04:00", true)] // windows may cross midnight
    [InlineData("12:00", "22:00-04:00", false)]
    [InlineData("12:00", "whenever", true)] // an unreadable window never blocks an event
    [InlineData("12:00", "25:00-26:00", true)]
    public void InWindow_MatchesItsBoundaries(string now, string window, bool expected) =>
        Assert.Equal(expected, GameState.InWindow(now, window));

    [Fact]
    public void Inspirations_AppearWhileTheAppIsOpen_AndPayOutWhenResolved()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock, seed: 5, inspirations: [Def()]);
        var oc = state.Data.Ocs[0];
        var events = TestWorld.Capture(state);

        // The first one is due between 0.2 and 0.6 of a 25..70 minute interval.
        int seenAfter = WaitFor(state, oc.Id, maxSeconds: 2520);
        Assert.InRange(seenAfter, 300, 2520);
        Assert.Equal("t", state.PendingDef(oc.Id)!.Id);
        Assert.Contains(events, e => e.Kind == EventKind.Line && e.Text == "insp.pending");

        long treats = state.Data.Currencies.Treats;
        int curiosity = oc.TraitValue(Trait.Curiosity);
        state.ResolveInspiration(oc.Id, 0);
        Assert.False(state.HasPendingInspiration(oc.Id));
        Assert.Equal(treats + 1, state.Data.Currencies.Treats);
        Assert.Equal(curiosity + 4, oc.TraitValue(Trait.Curiosity));
        Assert.Equal(3, oc.Friendship);
        var record = Assert.Single(state.Data.Inspirations);
        Assert.Equal("t", record.Id);
        Assert.Equal(0, record.Option);
        Assert.Contains(events, e => e.Kind == EventKind.Line && e.Text == "insp.t.o0r");
    }

    [Fact]
    public void Resolving_CanPayCoinsWithinTheOptionsRange()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock, seed: 5, inspirations: [Def()]);
        var id = state.Data.Ocs[0].Id;
        Assert.True(WaitFor(state, id, 2520) > 0);
        long before = state.Data.Currencies.Coins;
        state.ResolveInspiration(id, 1);
        Assert.InRange(state.Data.Currencies.Coins - before, 2, 8);
    }

    [Fact]
    public void Resolving_WithoutAPendingInspirationIsRejected()
    {
        var state = TestWorld.State(inspirations: [Def()]);
        var error = Assert.Throws<GameRuleException>(() => state.ResolveInspiration(state.Data.Ocs[0].Id, 0));
        Assert.Equal("error.noInspiration", error.Reason);
    }

    [Fact]
    public void UnansweredInspirations_ExpireAfterThreeMinutes()
    {
        var state = TestWorld.State(seed: 5, inspirations: [Def(cooldown: 100_000)]);
        var id = state.Data.Ocs[0].Id;
        Assert.True(WaitFor(state, id, 2520) > 0);
        Run(state, 200);
        Assert.False(state.HasPendingInspiration(id));
        Assert.Empty(state.Data.Inspirations); // nothing was chosen, so nothing is remembered
    }

    [Fact]
    public void TimedInspirations_OnlyAppearInsideTheirWindow()
    {
        var clock = TestWorld.Clock(); // 14:00
        var state = TestWorld.State(clock, seed: 5, inspirations: [Def(time: "09:00-10:00")]);
        var id = state.Data.Ocs[0].Id;
        Assert.Equal(-1, WaitFor(state, id, 2700)); // outside the window it is never offered

        clock.NowLocal = clock.NowLocal.Date.AddHours(9.5);
        Assert.True(WaitFor(state, id, 400) > 0); // the next retry happens within five minutes
    }

    [Fact]
    public void LockedInspirations_WaitForLevelAndFriendship()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock, seed: 5, inspirations: [Def(id: "hard", minLevel: 5, minFriendship: 80)]);
        var oc = state.Data.Ocs[0];
        Assert.Equal(-1, WaitFor(state, oc.Id, 2700));

        oc.Level = 5;
        oc.Friendship = 80;
        Assert.True(WaitFor(state, oc.Id, 400) > 0);
    }

    [Fact]
    public void ResolvedInspirations_RespectTheirCooldown()
    {
        var state = TestWorld.State(seed: 5, inspirations: [Def(cooldown: 100_000)]);
        var id = state.Data.Ocs[0].Id;
        Assert.True(WaitFor(state, id, 2520) > 0);
        state.ResolveInspiration(id, 1);
        Assert.Equal(-1, WaitFor(state, id, 5000));
    }

    [Fact]
    public void Dismissing_ReschedulesInsteadOfDropping()
    {
        var state = TestWorld.State(seed: 5, inspirations: [Def(cooldown: 100_000)]);
        var id = state.Data.Ocs[0].Id;
        Assert.True(WaitFor(state, id, 2520) > 0);
        state.DismissInspiration(id);
        Assert.False(state.HasPendingInspiration(id));
        Assert.True(WaitFor(state, id, 3200) > 0); // back within 0.3..0.6 of the interval
    }

    [Fact]
    public void HiddenBuddies_GetNoInspirations()
    {
        var state = TestWorld.State(seed: 5, inspirations: [Def()]);
        var id = state.Data.Ocs[0].Id;
        state.SetActive(id, false);
        Assert.Equal(-1, WaitFor(state, id, 2700));
    }

    [Fact]
    public void BundledInspirations_AreWellFormed()
    {
        string path = Path.Combine(TestWorld.RepoRoot(), "data", "inspirations.json");
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var defs = JsonSerializer.Deserialize<List<InspirationDef>>(File.ReadAllText(path), options)!;
        Assert.NotEmpty(defs);
        Assert.Equal(defs.Count, defs.Select(d => d.Id).Distinct().Count());

        var en = TestWorld.Terms("en");
        var zh = TestWorld.Terms("zh-CN");
        foreach (var def in defs)
        {
            Assert.InRange(def.Weight, 1, 1000);
            Assert.InRange(def.CooldownSec, 60, 86_400);
            Assert.InRange(def.Options.Count, 2, 4);
            if (def.Time != null) Assert.Matches(@"^\d{2}:\d{2}-\d{2}:\d{2}$", def.Time);
            foreach (var terms in new[] { en, zh })
            {
                Assert.True(terms.ContainsKey($"insp.{def.Id}.text"), def.Id + " text");
                for (int i = 0; i < def.Options.Count; i++)
                {
                    Assert.True(terms.ContainsKey($"insp.{def.Id}.o{i}"), $"{def.Id} option {i}");
                    Assert.True(terms.ContainsKey($"insp.{def.Id}.o{i}r"), $"{def.Id} reply {i}");
                }
            }
        }
    }
}
