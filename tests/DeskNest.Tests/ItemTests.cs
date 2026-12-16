using DeskNest.Core;
using Xunit;

namespace DeskNest.Tests;

public class GachaTests
{
    [Fact]
    public void SinglePull_CostsAHundredCoinsAndAddsOnePiece()
    {
        var state = TestWorld.State();
        var events = TestWorld.Capture(state);
        state.Draw(1);
        Assert.Equal(Balance.StarterCoins - Balance.CapsuleCost, state.Data.Currencies.Coins);
        var capsule = Assert.Single(events, e => e.Kind == EventKind.Capsule);
        Assert.Equal(1, state.CountOwned(capsule.ItemId!));
        Assert.Contains(capsule.ItemId!, state.Data.Discovered);
        Assert.Equal(1, state.Data.Pity.Total);
    }

    [Fact]
    public void Pulling_RejectsOddCountsAndEmptyPurses()
    {
        var state = TestWorld.State();
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Draw(5));
        state.Data.Currencies.Coins = 99;
        Assert.Equal("error.noCoins", Assert.Throws<GameRuleException>(() => state.Draw(1)).Reason);
        Assert.Equal("error.noCoins", Assert.Throws<GameRuleException>(() => state.Draw(10)).Reason);
        Assert.Equal(0, state.Data.Pity.Total);
    }

    [Fact]
    public void TenPull_CostsNineHundred_AndAlwaysContainsARare()
    {
        for (uint seed = 1; seed <= 40; seed++)
        {
            var state = TestWorld.State(seed: seed);
            state.Data.Currencies.Coins = 1_000_000;
            var events = TestWorld.Capture(state);
            state.Draw(10);
            Assert.Equal(1_000_000 - Balance.CapsuleTenCost, state.Data.Currencies.Coins);
            var pulled = events.Where(e => e.Kind == EventKind.Capsule).ToList();
            Assert.Equal(10, pulled.Count);
            Assert.Contains(pulled, e => Enum.Parse<Rarity>(e.Text!) >= Rarity.R);
        }
    }

    [Fact]
    public void Pity_GuaranteesSOrBetterWithinFiftyPulls()
    {
        var state = TestWorld.State(seed: 7);
        int sinceS = 0, worst = 0;
        for (int i = 0; i < 5000; i++)
        {
            sinceS = state.RollRarity() >= Rarity.S ? 0 : sinceS + 1;
            worst = Math.Max(worst, sinceS);
        }
        Assert.True(worst <= Balance.PityS, $"went {worst} pulls without an S");
        Assert.Equal(5000, state.Data.Pity.Total);
    }

    [Fact]
    public void Pity_GuaranteesSSWithinOneHundredFiftyPulls()
    {
        var state = TestWorld.State(seed: 7);
        int sinceSS = 0, worst = 0, ss = 0;
        for (int i = 0; i < 3000; i++)
        {
            var r = state.RollRarity();
            if (r == Rarity.SS) ss++;
            sinceSS = r == Rarity.SS ? 0 : sinceSS + 1;
            worst = Math.Max(worst, sinceSS);
        }
        Assert.True(worst <= Balance.PitySS, $"went {worst} pulls without an SS");
        Assert.True(ss >= 3000 / Balance.PitySS - 1, $"only {ss} SS in 3000 pulls");
    }

    [Fact]
    public void Rates_MatchTheConfiguredDistribution()
    {
        var state = TestWorld.State(seed: 3);
        var counts = new Dictionary<Rarity, int>();
        const int n = 40_000;
        for (int i = 0; i < n; i++)
        {
            var r = state.RollRarity();
            counts[r] = counts.GetValueOrDefault(r) + 1;
        }
        // Pity bends the tail upward by at most one pull in fifty, so three points of slack is plenty.
        foreach (var (rarity, rate) in Balance.Rates)
            Assert.InRange(counts[rarity] / (double)n, rate - 0.03, rate + 0.03);
    }

    [Fact]
    public void EveryTenDiscoveries_PaysTwoGems()
    {
        var state = TestWorld.State();
        // The starter pieces already count as discoveries, so the first milestone is closer than ten pulls.
        int known = state.Catalog.Parts.Values.Count(p => p.Source != ItemSource.Custom && state.Data.Discovered.Contains(p.Id));
        Assert.Equal(Balance.RequiredSlots.Length, known);
        var fresh = state.Catalog.GachaPool.Where(p => !state.Data.Discovered.Contains(p.Id)).Take(25).ToList();
        int toFirst = Balance.MilestoneStep - known;
        foreach (var p in fresh.Take(toFirst - 1)) state.AddItem(p.Id);
        Assert.Equal(0, state.Data.Currencies.Gems);
        state.AddItem(fresh[toFirst - 1].Id);
        Assert.Equal(Balance.MilestoneGems, state.Data.Currencies.Gems);
        foreach (var p in fresh.Skip(toFirst).Take(Balance.MilestoneStep)) state.AddItem(p.Id);
        Assert.Equal(2 * Balance.MilestoneGems, state.Data.Currencies.Gems);
        state.AddItem(fresh[0].Id); // a duplicate is not a new discovery
        Assert.Equal(2 * Balance.MilestoneGems, state.Data.Currencies.Gems);
        Assert.Contains("disc10", state.Data.ClaimedMilestones);
    }
}

public class ItemTests
{
    [Fact]
    public void Dismantling_TakesOnlySpareCopies()
    {
        var state = TestWorld.State();
        var part = TestWorld.Part(state.Catalog, Slot.Hat, Rarity.S);
        state.AddItem(part.Id, 3);
        var oc = state.Data.Ocs[0];
        state.Equip(oc.Id, part.Id);
        Assert.Equal(2, state.Dismantle(part.Id, 99));
        Assert.Equal(2 * Balance.DismantleShards(Rarity.S), state.Data.Currencies.Shards);
        Assert.Equal(1, state.CountOwned(part.Id));
        Assert.Equal("error.noneToDismantle", Assert.Throws<GameRuleException>(() => state.Dismantle(part.Id)).Reason);
    }

    [Fact]
    public void Crafting_SpendsShards()
    {
        var state = TestWorld.State();
        var part = TestWorld.Part(state.Catalog, Slot.Tail, Rarity.R);
        Assert.Equal("error.notEnoughShards", Assert.Throws<GameRuleException>(() => state.Craft(part.Id)).Reason);
        state.Data.Currencies.Shards = Balance.CraftCost(Rarity.R);
        Assert.Equal(part, state.Craft(part.Id));
        Assert.Equal(0, state.Data.Currencies.Shards);
        Assert.Equal(1, state.CountOwned(part.Id));
    }

    [Fact]
    public void Synthesizing_ThreeSparesBecomeTheNextRarity()
    {
        var state = TestWorld.State();
        var n = TestWorld.Part(state.Catalog, Slot.HairFront, Rarity.N);
        state.AddItem(n.Id, 4);
        var oc = state.Data.Ocs[0];
        state.Equip(oc.Id, n.Id);
        var result = state.Synthesize(n.Id);
        Assert.Equal(Rarity.R, result.Rarity);
        Assert.Equal(Slot.HairFront, result.Slot);
        Assert.Equal(1, state.CountOwned(n.Id)); // the worn copy stays
        Assert.Equal(1, state.CountOwned(result.Id));
        Assert.Equal(1, state.Data.Stats.TotalSynthesis);
    }

    [Fact]
    public void Synthesizing_RejectsMaxRarity_StartersAndTooFewCopies()
    {
        var state = TestWorld.State();
        var ss = TestWorld.Part(state.Catalog, Slot.Hat, Rarity.SS);
        state.AddItem(ss.Id, 3);
        Assert.Equal("error.maxRarity", Assert.Throws<GameRuleException>(() => state.Synthesize(ss.Id)).Reason);

        var starter = state.Catalog.StarterFor(Slot.Body)!;
        Assert.Equal("error.cannotSynthesize", Assert.Throws<GameRuleException>(() => state.Synthesize(starter.Id)).Reason);

        var n = TestWorld.Part(state.Catalog, Slot.Hat, Rarity.N);
        state.AddItem(n.Id, 2);
        Assert.Equal("error.needThree", Assert.Throws<GameRuleException>(() => state.Synthesize(n.Id)).Reason);
    }

    [Fact]
    public void AUniqueGachaPiece_CanOnlyBeWornByOneBuddy()
    {
        var state = TestWorld.State();
        var a = state.Data.Ocs[0];
        var b = state.CreateOc("Beta");
        var hat = TestWorld.Part(state.Catalog, Slot.Hat, Rarity.S);
        Assert.Equal("error.notOwned", Assert.Throws<GameRuleException>(() => state.Equip(a.Id, hat.Id)).Reason);
        state.AddItem(hat.Id);
        state.Equip(a.Id, hat.Id);
        Assert.Equal("error.copyInUse", Assert.Throws<GameRuleException>(() => state.Equip(b.Id, hat.Id)).Reason);
        state.AddItem(hat.Id);
        state.Equip(b.Id, hat.Id);
        Assert.Equal(hat.Id, b.Slots[Slot.Hat]);
        // Starter pieces are shared freely.
        state.Equip(b.Id, state.Catalog.StarterFor(Slot.Face)!.Id);
        Assert.Equal(2, state.WearingCount(hat.Id)); // one on each buddy
    }

    [Fact]
    public void RequiredSlots_FallBackToStarterPieces()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        var body = TestWorld.Part(state.Catalog, Slot.Body, Rarity.R);
        var hat = TestWorld.Part(state.Catalog, Slot.Hat, Rarity.R);
        state.AddItem(body.Id);
        state.AddItem(hat.Id);
        state.Equip(oc.Id, body.Id);
        state.Equip(oc.Id, hat.Id);
        state.Unequip(oc.Id, Slot.Hat);
        Assert.False(oc.Slots.ContainsKey(Slot.Hat));
        state.Unequip(oc.Id, Slot.Body);
        Assert.Equal(state.Catalog.StarterFor(Slot.Body)!.Id, oc.Slots[Slot.Body]);
        state.Equip(oc.Id, body.Id);
        state.ResetLook(oc.Id);
        Assert.Equal(state.Catalog.StarterFor(Slot.Body)!.Id, oc.Slots[Slot.Body]);
    }

    [Fact]
    public void RandomLooks_NeverLeaveRequiredSlotsEmpty()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        foreach (var p in state.Catalog.GachaPool) state.AddItem(p.Id, 3);
        var pal = state.Catalog.Palettes;
        for (int i = 0; i < 50; i++)
        {
            state.RandomizeLook(oc.Id);
            Assert.All(Balance.RequiredSlots, slot => Assert.True(oc.Slots.ContainsKey(slot)));
            Assert.All(oc.Slots.Values, id => Assert.True(state.Owns(state.Catalog.Find(id)!)));
            Assert.InRange(oc.Colors.Skin, 0, pal.Skin.Count - 1);
            Assert.InRange(oc.Colors.Hair, 0, pal.Hair.Count - 1);
            Assert.InRange(oc.Colors.Eye, 0, pal.Eye.Count - 1);
            Assert.InRange(oc.Colors.Accent, 0, pal.Accent.Count - 1);
        }
        Assert.Equal(50, oc.Rerolls);
    }
}
