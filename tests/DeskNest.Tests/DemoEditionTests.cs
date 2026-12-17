using DeskNest.Core;
using Xunit;

namespace DeskNest.Tests;

/// <summary>The demo build cuts content; every cut must be a rule, not a convention in the UI.</summary>
public class DemoEditionTests
{
    private static GameState Demo(uint seed = 3) => TestWorld.State(seed: seed, edition: Edition.Demo);

    [Fact]
    public void Demo_CapsTheCapsuleMachineAtRare()
    {
        var state = Demo();
        state.Data.Currencies.Coins = 10_000_000;
        for (int i = 0; i < 150; i++) state.Draw(10);
        Assert.Equal(1500, state.Data.Pity.Total);
        Assert.All(state.Catalog.GachaPool.Where(p => p.Rarity >= Rarity.S), p => Assert.Equal(0, state.CountOwned(p.Id)));
        // The pity counters keep counting underneath, so they are already past their thresholds in the full game.
        Assert.Equal(1500, state.Data.Pity.SinceS);
        Assert.Equal(1500, state.Data.Pity.SinceSS);
    }

    [Fact]
    public void Demo_StopsLevelsAtTwelve()
    {
        var state = Demo();
        var oc = state.Data.Ocs[0];
        Assert.Equal(Balance.DemoMaxLevel, state.LevelCap);
        state.AddExp(oc, 1_000_000);
        Assert.Equal(Balance.DemoMaxLevel, oc.Level);
        Assert.Equal(0, oc.Exp);
    }

    [Fact]
    public void Demo_HoldsFourBuddies()
    {
        var state = Demo();
        while (state.Data.Ocs.Count < Balance.DemoMaxOcs) state.CreateOc("Buddy");
        Assert.Equal("error.demoLimit", Assert.Throws<GameRuleException>(() => state.CreateOc("One too many")).Reason);
    }

    [Fact]
    public void Demo_MergesUpToRare_ButNoFurther()
    {
        var state = Demo();
        var n = TestWorld.Part(state.Catalog, Slot.Hat, Rarity.N);
        state.AddItem(n.Id, 4);
        Assert.Equal(Rarity.R, state.Synthesize(n.Id).Rarity);

        var r = TestWorld.Part(state.Catalog, Slot.Hat, Rarity.R);
        state.AddItem(r.Id, 3);
        int before = state.CountOwned(r.Id); // the first merge may already have produced one of these
        Assert.Equal("error.demoLocked", Assert.Throws<GameRuleException>(() => state.Synthesize(r.Id)).Reason);
        Assert.Equal(before, state.CountOwned(r.Id)); // nothing was taken
    }

    [Fact]
    public void Demo_CannotCraftKeptPieces()
    {
        var state = Demo();
        state.Data.Currencies.Shards = 9_999;
        var s = TestWorld.Part(state.Catalog, Slot.Tail, Rarity.S);
        Assert.Equal("error.demoLocked", Assert.Throws<GameRuleException>(() => state.Craft(s.Id)).Reason);
        Assert.Equal(9_999, state.Data.Currencies.Shards);
        state.Craft(TestWorld.Part(state.Catalog, Slot.Tail, Rarity.R).Id);
    }

    [Fact]
    public void Demo_HasAFinishLine()
    {
        var state = Demo();
        var events = TestWorld.Capture(state);
        var missing = state.DiscoverableParts.Where(p => !state.Data.Discovered.Contains(p.Id)).ToList();
        Assert.NotEmpty(missing);
        foreach (var part in missing.SkipLast(1)) state.AddItem(part.Id);
        Assert.DoesNotContain("demoComplete", state.Data.ClaimedMilestones);
        state.AddItem(missing[^1].Id);
        Assert.Contains("demoComplete", state.Data.ClaimedMilestones);
        state.AddItem(missing[0].Id);
        state.Tick(1); // events queued by AddItem go out with the next flush
        Assert.Equal(1, events.Count(e => e.Kind == EventKind.Milestone && e.Text == "demoComplete"));
    }

    [Fact]
    public void Demo_OnlyCountsWhatItOffers()
    {
        var state = Demo();
        Assert.NotEmpty(state.DiscoverableParts);
        Assert.All(state.DiscoverableParts, p => Assert.True(state.IsAvailable(p), p.Id));
        Assert.DoesNotContain(state.DiscoverableParts, p => p.Source == ItemSource.Gacha && p.Rarity >= Rarity.S);
        Assert.Contains(state.Catalog.Parts.Values, p => !state.IsAvailable(p)); // the kept pieces still exist in the catalogue
    }

    [Fact]
    public void Demo_StillWearsBetterPiecesThatArrivedInASave()
    {
        var state = Demo();
        var s = TestWorld.Part(state.Catalog, Slot.Hat, Rarity.S);
        state.AddItem(s.Id); // as an older save made in the full game would have it
        state.Equip(state.Data.Ocs[0].Id, s.Id);
        Assert.Equal(s.Id, state.Data.Ocs[0].Slots[Slot.Hat]);
    }

    [Fact]
    public void FullEdition_HasNoDemoLimits()
    {
        var state = TestWorld.State(seed: 3);
        Assert.Equal(Edition.Full, state.Edition);
        Assert.Equal(Balance.MaxLevel, state.LevelCap);
        Assert.True(state.IsAvailable(TestWorld.Part(state.Catalog, Slot.Hat, Rarity.SS)));
        state.Data.Currencies.Coins = 10_000_000;
        for (int i = 0; i < 150; i++) state.Draw(10);
        Assert.Contains(state.Catalog.GachaPool.Where(p => p.Rarity >= Rarity.S), p => state.CountOwned(p.Id) > 0);
        Assert.DoesNotContain("demoComplete", state.Data.ClaimedMilestones);
    }
}
