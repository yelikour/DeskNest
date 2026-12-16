using System.Text.Json;
using DeskNest.Core;
using Xunit;

namespace DeskNest.Tests;

public class LifecycleTests
{
    [Fact]
    public void Buddies_AreCappedInTotalAndOnTheDesktop()
    {
        var state = TestWorld.State();
        while (state.Data.Ocs.Count < Balance.MaxOcs) state.CreateOc("Buddy");
        Assert.Equal("error.tooManyOcs", Assert.Throws<GameRuleException>(() => state.CreateOc("One too many")).Reason);
        Assert.Equal(Balance.MaxActiveOcs, state.Data.Ocs.Count(o => o.Active));
        Assert.All(state.Data.Ocs.Skip(Balance.MaxActiveOcs), o => Assert.False(o.Active));
        Assert.All(state.Data.Ocs.Select(o => o.Id), id => Assert.Single(state.Data.Ocs, o => o.Id == id));
    }

    [Fact]
    public void TooManyBuddiesOnTheDesktop_IsRejected()
    {
        var state = TestWorld.State();
        var first = state.Data.Ocs[0];
        while (state.Data.Ocs.Count(o => o.Active) < Balance.MaxActiveOcs) state.CreateOc("Buddy");
        var spare = state.CreateOc("Spare"); // the desktop is full, so this one waits in the nest
        Assert.False(spare.Active);
        Assert.Equal("error.tooManyActive", Assert.Throws<GameRuleException>(() => state.SetActive(spare.Id, true)).Reason);
        state.SetActive(first.Id, false); // make room, then the spare may come out
        state.SetActive(first.Id, true);
        Assert.True(first.Active);
    }

    [Fact]
    public void DeletingTheLastBuddy_BringsInANewOne()
    {
        var state = TestWorld.State();
        state.DeleteOc(state.Data.Ocs[0].Id);
        var oc = Assert.Single(state.Data.Ocs);
        Assert.Equal(oc.Id, state.Data.SelectedOcId);
        Assert.All(Balance.RequiredSlots, slot => Assert.True(oc.Slots.ContainsKey(slot)));
    }

    [Fact]
    public void Names_AreTrimmedAndTruncated()
    {
        var state = TestWorld.State();
        var id = state.Data.Ocs[0].Id;
        state.RenameOc(id, "  Bob  ");
        Assert.Equal("Bob", state.Data.Ocs[0].Name);
        state.RenameOc(id, new string('x', 40));
        Assert.Equal(16, state.Data.Ocs[0].Name.Length);
        state.RenameOc(id, "   ");
        Assert.Equal(state.I18n.T("oc.unnamed"), state.Data.Ocs[0].Name);
        var created = state.CreateOc("  ");
        Assert.Equal(state.I18n.T("oc.defaultName", ("n", 2)), created.Name);
    }

    [Fact]
    public void PositionAndLookChanges_AreRecorded()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        state.SetX(oc.Id, 0.25f);
        state.SetSize(oc.Id, 1.8f);
        state.SetFacing(oc.Id, -1);
        state.SetScreen(oc.Id, 1);
        state.SetModeAll(Mode.Corner);
        Assert.Equal(0.25f, oc.X);
        Assert.Equal(1.8f, oc.Size);
        Assert.Equal(-1, oc.Facing);
        Assert.Equal(1, oc.Screen);
        Assert.Equal(Mode.Corner, oc.Mode);
        state.SetColors(oc.Id, new OcColors { Skin = 2, Hair = 1, Eye = 1, Accent = 0 });
        Assert.Equal(2, oc.Colors.Skin);
        state.CycleColor(oc.Id, TintChannel.Skin, -10);
        Assert.InRange(oc.Colors.Skin, 0, state.Catalog.Palettes.Skin.Count - 1);
    }

    [Fact]
    public void UnknownBuddiesAndPieces_ProduceFriendlyErrors()
    {
        var state = TestWorld.State();
        Assert.Equal("error.ocNotFound", Assert.Throws<GameRuleException>(() => state.Pat("oc_nope")).Reason);
        Assert.Equal("error.itemNotFound", Assert.Throws<GameRuleException>(() => state.Equip(state.Data.Ocs[0].Id, "pack:ghost")).Reason);
    }

    [Fact]
    public void DailyGift_IsClaimableOnceADay()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        Assert.True(state.CanClaimDailyGift);
        Assert.True(state.ClaimDailyGift());
        Assert.Equal(Balance.StarterCoins + Balance.DailyGiftCoins, state.Data.Currencies.Coins);
        Assert.Equal(Balance.DailyGiftGems, state.Data.Currencies.Gems);
        Assert.Equal(3 + Balance.DailyGiftTreats, state.Data.Currencies.Treats);
        Assert.False(state.CanClaimDailyGift);
        Assert.False(state.ClaimDailyGift());
        clock.AdvanceDays(1);
        Assert.True(state.ClaimDailyGift());
    }

    [Fact]
    public void FocusSession_PaysOutWhenTheTimeIsUp()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        var events = TestWorld.Capture(state);
        var sitter = state.Data.Ocs[0];
        var stander = state.CreateOc("Stand");
        state.SetMode(sitter.Id, Mode.Row);

        state.StartFocus(25);
        Assert.Equal(25 * 60, state.FocusRemainingSeconds);
        Assert.Equal(Mood.Focus, state.MoodOf(sitter));
        Assert.NotEqual(Mood.Focus, state.MoodOf(stander));
        Assert.Equal("error.focusRunning", Assert.Throws<GameRuleException>(() => state.StartFocus(5)).Reason);

        clock.Advance(TimeSpan.FromMinutes(26));
        state.Tick(1);
        Assert.False(state.Data.Focus.Running);
        Assert.True(state.Data.Currencies.Coins >= Balance.StarterCoins + 25 * Balance.FocusCoinsPerMinute);
        Assert.Equal(2, sitter.Level); // 25 * 2 exp: 40 to level, 10 left over
        Assert.Equal(10, sitter.Exp);
        Assert.Equal(0, stander.Exp);
        Assert.Contains(events, e => e.Kind == EventKind.FocusDone);
    }

    [Fact]
    public void StoppingAFocusEarly_PaysNothing()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        state.StartFocus(50);
        clock.Advance(TimeSpan.FromMinutes(10));
        state.StopFocus();
        state.Tick(1);
        Assert.False(state.Data.Focus.Running);
        Assert.Equal(0, state.FocusRemainingSeconds);
        Assert.Equal(Balance.StarterCoins, state.Data.Currencies.Coins);
    }

    [Fact]
    public void FocusLength_IsClampedToSensibleBounds()
    {
        var state = TestWorld.State();
        state.StartFocus(1);
        Assert.Equal(5 * 60, state.FocusRemainingSeconds);
    }

    [Fact]
    public void VisitCards_TravelThroughJson()
    {
        var sender = TestWorld.State();
        var card = sender.ExportVisitCard(sender.Data.Ocs[0].Id);
        Assert.Equal("test", card.PackId);

        var hostClock = TestWorld.Clock();
        var host = TestWorld.State(hostClock);
        var received = JsonSerializer.Deserialize<VisitCard>(JsonSerializer.Serialize(card, SaveIO.Options), SaveIO.Options)!;
        received.Slots[Slot.Hat] = "gone-pack:hat"; // a piece this installation has never seen
        received.Name = new string('n', 40);

        var visit = host.ImportVisitCard(received, 120);
        Assert.Equal("test", visit.Card.PackId);
        Assert.False(visit.Card.Slots.ContainsKey(Slot.Hat));
        Assert.Equal(16, visit.Card.Name.Length);
        Assert.Equal(120, visit.Duration);

        hostClock.Advance(TimeSpan.FromSeconds(121));
        host.Tick(1);
        Assert.Empty(host.Data.Guests);

        host.SendGuestHome(3); // out of range is ignored
        Assert.Equal(host.I18n.T("guest.unnamed"), host.ImportVisitCard(new VisitCard { Name = "" }).Card.Name);
        host.SendGuestHome(0);
        Assert.Empty(host.Data.Guests);
    }

    [Fact]
    public void AtMostSixGuests_VisitAtOnce()
    {
        var state = TestWorld.State();
        for (int i = 0; i < 8; i++) Welcome(state, i);
        Assert.Equal(6, state.Data.Guests.Count);
        Assert.Equal("Guest 2", state.Data.Guests[0].Card.Name);

        static void Welcome(GameState s, int i) => s.ImportVisitCard(new VisitCard { Name = $"Guest {i}" });
    }

    [Fact]
    public void CustomPieces_AreAlwaysOwned_AndIndexedOnRefresh()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        var piece = new PartDef { Name = "custom/star", Slot = Slot.Custom, File = "star.png", Rarity = Rarity.N, Source = ItemSource.Custom, Layer = 20 };

        Assert.Null(state.Catalog.Find("custom:custom/star"));
        state.AddCustomPart(piece);
        state.RefreshCatalog();
        var indexed = state.Catalog.Find("custom:custom/star");
        Assert.NotNull(indexed);
        Assert.True(state.Owns(indexed!));
        Assert.DoesNotContain(indexed!, state.Catalog.GachaPool); // never sold by the machine
        state.Equip(oc.Id, indexed!.Id);
        Assert.Equal(indexed.Id, oc.Slots[Slot.Custom]);

        state.AddCustomPart(new PartDef { Name = "custom/star", Slot = Slot.Hat, File = "star2.png", Source = ItemSource.Custom });
        Assert.Single(state.Data.CustomParts); // uploading under the same name replaces the piece

        state.RemoveCustomPart(state.Data.CustomParts[0]);
        state.RefreshCatalog();
        Assert.Null(state.Catalog.Find("custom:custom/star"));
        Assert.False(oc.Slots.ContainsKey(Slot.Custom));
    }

    [Fact]
    public void SettingChanges_BumpTheRevision()
    {
        var state = TestWorld.State();
        int before = state.Revision;
        state.UpdateSettings(s => s.Mute = true);
        Assert.True(state.Revision > before);
        Assert.True(state.Data.Settings.Mute);
    }

    [Fact]
    public void ChangingCatalogs_DropsPiecesThatNoLongerExist()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        var body = TestWorld.Part(state.Catalog, Slot.Body, Rarity.R);
        state.AddItem(body.Id);
        state.Equip(oc.Id, body.Id);

        // The same save opened where that piece no longer exists: back to the free starter piece.
        state.SetCatalog(new Catalog([TestWorld.Pack(withGacha: false)]), []);
        Assert.Equal(state.Catalog.StarterFor(Slot.Body)!.Id, oc.Slots[Slot.Body]);
    }

    [Fact]
    public void Events_AreBatchedPerCommand()
    {
        var state = TestWorld.State();
        var batches = new List<List<EventKind>>();
        state.Emitted += batch => batches.Add(batch.Select(e => e.Kind).ToList());
        state.ClaimDailyGift();
        var single = Assert.Single(batches);
        Assert.Equal(
            new[] { EventKind.Coins, EventKind.Gems, EventKind.Treats, EventKind.DailyGift },
            single.OrderBy(k => k).ToList());
    }

    [Fact]
    public void Mood_FollowsTheHourAndRecentAttention()
    {
        var clock = TestWorld.Clock(); // 14:00
        var state = TestWorld.State(clock);
        var oc = state.Data.Ocs[0];
        Assert.Equal(Mood.Neutral, state.MoodOf(oc));

        clock.NowLocal = new DateTime(2026, 12, 16, 23, 30, 0);
        Assert.Equal(Mood.Sleepy, state.MoodOf(oc));
        clock.NowLocal = new DateTime(2026, 12, 17, 5, 59, 0);
        Assert.Equal(Mood.Sleepy, state.MoodOf(oc));

        clock.NowLocal = new DateTime(2026, 12, 17, 14, 0, 0);
        clock.Advance(TimeSpan.FromHours(25));
        Assert.Equal(Mood.Lonely, state.MoodOf(oc));
        oc.Traits[Trait.Mischief] = 80;
        Assert.Equal(Mood.Grumpy, state.MoodOf(oc));

        clock.Advance(TimeSpan.FromHours(-1));
        oc.Traits[Trait.Mischief] = 50;
        oc.Traits[Trait.Energy] = 90;
        Assert.Equal(Mood.Excited, state.MoodOf(oc));
        oc.Traits[Trait.Shyness] = 90;
        Assert.Equal(Mood.Shy, state.MoodOf(oc));
    }

    [Fact]
    public void Guests_GoHomeWhenTheirVisitIsOver()
    {
        var clock = TestWorld.Clock();
        var state = TestWorld.State(clock);
        state.ImportVisitCard(new VisitCard { Name = "Visitor" }, 30); // clamped to a one-minute visit
        clock.Advance(TimeSpan.FromSeconds(61));
        state.Tick(1);
        Assert.Empty(state.Data.Guests);
    }
}
