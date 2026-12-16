using DeskNest.Core;
using Xunit;

namespace DeskNest.Tests;

public class EconomyTests
{
    [Fact]
    public void NewSave_HasOneBuddyInStarterLook()
    {
        var state = TestWorld.State();
        var oc = Assert.Single(state.Data.Ocs);
        Assert.Equal(oc.Id, state.Data.SelectedOcId);
        Assert.Equal(Balance.StarterCoins, state.Data.Currencies.Coins);
        Assert.Equal(3, state.Data.Currencies.Treats);
        Assert.Equal(1, oc.Level);
        Assert.All(Balance.RequiredSlots, slot => Assert.True(oc.Slots.ContainsKey(slot), slot + " is missing"));
        Assert.All(oc.Slots.Values, id => Assert.NotNull(state.Catalog.Find(id)));
        Assert.All(Catalog.AllTraits, t => Assert.Equal(50, oc.TraitValue(t)));
        Assert.Equal(0, state.Data.Pity.Total);
    }

    [Fact]
    public void IdleDrip_EarnsAboutTwoHundredthsOfACoinPerSecond()
    {
        var state = TestWorld.State();
        // 250 s: long before the first inspiration can be due, so nothing else moves the number.
        for (int i = 0; i < 250; i++) state.Tick(1);
        Assert.InRange(state.Data.Currencies.Coins, Balance.StarterCoins + 4, Balance.StarterCoins + 5);
        Assert.Equal(250, state.Data.Stats.PlaySeconds);
    }

    [Fact]
    public void IdleDrip_StopsForHiddenBuddies()
    {
        var state = TestWorld.State();
        state.SetActive(state.Data.Ocs[0].Id, false);
        for (int i = 0; i < 250; i++) state.Tick(1);
        Assert.Equal(Balance.StarterCoins, state.Data.Currencies.Coins);
    }

    [Fact]
    public void IdleDrip_GrowsWithLevelAndFriendship()
    {
        var state = TestWorld.State();
        state.Data.Ocs[0].Level = 11;
        state.Data.Ocs[0].Friendship = 500;
        // (1 + 0.08 * 10) * (1 + 500 / 1000) = 2.7x
        Assert.Equal(2.7, Balance.IdleMultiplier(state.Data.Ocs[0]), 6);
        for (int i = 0; i < 250; i++) state.Tick(1);
        Assert.InRange(state.Data.Currencies.Coins, Balance.StarterCoins + 13, Balance.StarterCoins + 14);
    }

    [Fact]
    public void OfflineGain_IsHalfRate_AndCappedByHours()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        clock.Advance(TimeSpan.FromHours(20));
        var (coins, seconds) = state.OfflineGain();
        Assert.Equal(8 * 3600, seconds);
        // 0.02 coins/s * 8 h * 50 %
        Assert.InRange(coins, 287, 288);
        state.UpdateSettings(s => s.OfflineCapHours = 0);
        Assert.Equal((0L, 0L), state.OfflineGain());
        state.UpdateSettings(s => s.OfflineCapHours = 24);
        Assert.Equal(20 * 3600, state.OfflineGain().Seconds);
    }

    [Fact]
    public void ApplyOfflineGain_PaysOnce()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        clock.Advance(TimeSpan.FromMinutes(10)); // 0.02 * 600 s * 50 % = 6 coins
        var first = state.ApplyOfflineGain();
        Assert.InRange(first.Coins, 5, 6);
        Assert.Equal(600, first.Seconds);
        Assert.Equal((0L, 0L), state.ApplyOfflineGain());
    }

    [Fact]
    public void LongGapsWhileRunning_AreTreatedAsOfflineTime()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        var events = TestWorld.Capture(state);
        state.Tick(1);
        clock.Advance(TimeSpan.FromHours(3));
        state.Tick(1);
        // 0.02 * 3 h * 50 % = 108 coins
        Assert.InRange(state.Data.Currencies.Coins, Balance.StarterCoins + 107, Balance.StarterCoins + 108);
        Assert.Contains(events, e => e.Kind == EventKind.Coins && e.Text == "offline");
    }

    [Fact]
    public void Keystrokes_CountAndRewardBuddiesSittingInRow()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        state.SetMode(oc.Id, Mode.Row);
        for (int i = 0; i < 100; i++) state.OnKeystroke();
        Assert.Equal(100, state.Data.Stats.TotalKeystrokes);
        Assert.Equal(100, state.Data.Stats.KeystrokesToday);
        Assert.Equal(100, oc.Keystrokes);
        Assert.Equal(Balance.ExpPerKeystrokeTick, oc.Exp);
        Assert.Equal(Balance.KeystrokesPerExpTick, state.KeystrokeProgressToNextExp);
    }

    [Fact]
    public void Keystrokes_IgnoreBuddiesWhoStandOrPeek()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        state.SetMode(oc.Id, Mode.Corner);
        for (int i = 0; i < 100; i++) state.OnKeystroke();
        Assert.Equal(0, oc.Exp);
        Assert.Equal(Balance.StarterCoins, state.Data.Currencies.Coins); // nobody is typing along: no drops
    }

    [Fact]
    public void Keystrokes_SometimesDropCoins()
    {
        var state = TestWorld.State();
        state.SetMode(state.Data.Ocs[0].Id, Mode.Row);
        state.OnKeystroke(); // opens today's counter
        long before = state.Data.Currencies.Coins;
        for (int i = 0; i < 5000; i++) state.OnKeystroke();
        // 4 % of 5000 presses drop 1, 3, 10 or 50 coins (weighted 850 / 120 / 25 / 5): about 340 in total.
        Assert.InRange(state.Data.Currencies.Coins - before, 150, 900);
        Assert.Equal(5001, state.Data.Stats.TotalKeystrokes);
    }

    [Fact]
    public void KeystrokeCounter_ResetsAtTheDayBoundary()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        for (int i = 0; i < 100; i++) state.OnKeystroke();
        clock.AdvanceDays(1);
        state.OnKeystroke();
        Assert.Equal(1, state.Data.Stats.KeystrokesToday);
        Assert.Equal(100, state.Data.Stats.BestKeystrokeDay);
        Assert.Equal(101, state.Data.Stats.TotalKeystrokes);
    }

    [Fact]
    public void Pats_RewardUpToTheDailyCap_ThenResetNextDay()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        var id = state.Data.Ocs[0].Id;
        for (int i = 0; i < Balance.PatDailyCap; i++) Assert.True(state.Pat(id));
        Assert.False(state.Pat(id));
        Assert.Equal(Balance.PatDailyCap * Balance.PatFriendship, state.Data.Ocs[0].Friendship);
        Assert.Equal(Balance.PatDailyCap + 1, state.Data.Stats.TotalPets); // a capped pat still counts as a pat
        clock.AdvanceDays(1);
        Assert.True(state.Pat(id));
    }

    [Fact]
    public void Strokes_ShareTheDailyCap()
    {
        var state = TestWorld.State();
        var id = state.Data.Ocs[0].Id;
        for (int i = 0; i < Balance.StrokeDailyCap; i++) Assert.True(state.Stroke(id));
        Assert.False(state.Stroke(id));
        Assert.Equal(Balance.StrokeDailyCap * Balance.StrokeFriendship, state.Data.Ocs[0].Friendship);
    }

    [Fact]
    public void Feeding_NeedsTreats()
    {
        var state = TestWorld.State();
        var id = state.Data.Ocs[0].Id;
        while (state.Data.Currencies.Treats > 0) state.Feed(id);
        var error = Assert.Throws<GameRuleException>(() => state.Feed(id));
        Assert.Equal("error.noTreats", error.Reason);
        var oc = state.Data.Ocs[0];
        Assert.Equal(3, oc.Fed);
        Assert.Equal(3 * Balance.FeedFriendship, oc.Friendship);
        // 3 x 20 exp: 40 to reach level 2, 20 left over.
        Assert.Equal(2, oc.Level);
        Assert.Equal(20, oc.Exp);
    }

    [Fact]
    public void Poking_IsAlwaysAllowed()
    {
        var state = TestWorld.State();
        var id = state.Data.Ocs[0].Id;
        for (int i = 0; i < 50; i++) state.Poke(id);
        Assert.Equal(50 * Balance.PokeFriendship, state.Data.Ocs[0].Friendship);
    }

    [Fact]
    public void LevellingUp_PaysASkillPointAndAGem_ThreeEveryFifthLevel()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        var c = state.Data.Currencies;
        Assert.Equal(40, Balance.ExpToNext(1));
        state.AddExp(oc, 39);
        Assert.Equal(1, oc.Level);
        state.AddExp(oc, 1);
        Assert.Equal(2, oc.Level);
        Assert.Equal(0, oc.Exp);
        Assert.Equal(1, c.SkillPoints);
        Assert.Equal(1, c.Gems);
        // Levels 2, 3 and 4 cost 60, 80 and 100; reaching level 5 pays three gems.
        state.AddExp(oc, 60 + 80 + 100);
        Assert.Equal(5, oc.Level);
        Assert.Equal(0, oc.Exp);
        Assert.Equal(6, c.Gems); // one gem per level, three for reaching level 5
        Assert.Equal(4, c.SkillPoints); // one per level gained

        oc.Level = Balance.MaxLevel;
        oc.Exp = 0;
        state.AddExp(oc, 9999);
        Assert.Equal(Balance.MaxLevel, oc.Level);
        Assert.Equal(0, oc.Exp);
        Assert.Equal(4, c.SkillPoints);
    }

    [Fact]
    public void UnlockingActsAndExpressions_SpendsTheRightCurrency()
    {
        var state = TestWorld.State();
        var id = state.Data.Ocs[0].Id;
        var oc = state.Data.Ocs[0];
        var act = Catalog.Acts.First(a => a.Cost > 0);
        var expression = Catalog.Expressions.First(e => !e.Starter);

        Assert.Equal("error.noSkillPoints", Assert.Throws<GameRuleException>(() => state.UnlockAct(id, act.Id)).Reason);
        state.Data.Currencies.SkillPoints = act.Cost;
        Assert.True(state.UnlockAct(id, act.Id));
        Assert.Equal(0, state.Data.Currencies.SkillPoints);
        Assert.Contains(act.Id, oc.UnlockedActs);
        Assert.False(state.UnlockAct(id, act.Id)); // already known

        Assert.Equal("error.noGems", Assert.Throws<GameRuleException>(() => state.UnlockExpression(id, expression.Id)).Reason);
        state.AddGems(expression.Cost);
        Assert.True(state.UnlockExpression(id, expression.Id));
        Assert.Equal(0, state.Data.Currencies.Gems);
        Assert.Contains(expression.Id, oc.UnlockedExpressions);
        Assert.All(Catalog.Expressions.Where(e => e.Starter), e => Assert.Contains(e.Id, oc.UnlockedExpressions));
    }

    [Fact]
    public void FriendshipAndTraits_StayInsideTheirRanges()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        state.AddFriendship(oc, 5000);
        Assert.Equal(1000, oc.Friendship);
        state.AddFriendship(oc, -5000);
        Assert.Equal(0, oc.Friendship);
    }
}
