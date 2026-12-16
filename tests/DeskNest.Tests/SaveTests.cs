using System.Text.Json;
using DeskNest.Core;
using Xunit;

namespace DeskNest.Tests;

public class SaveTests
{
    [Fact]
    public void RoundTrip_PreservesState()
    {
        var state = TestWorld.State();
        var oc = state.Data.Ocs[0];
        state.CreateOc("Second");
        state.SetMode(oc.Id, Mode.Row);
        state.SetSize(oc.Id, 1.4f);
        state.RenameOc(oc.Id, "Mika");
        oc.Topic = new TopicFields { Claim = "this one", UserCall = "boss", Prefix = "[", Suffix = "!" };
        state.AddItem(TestWorld.Part(state.Catalog, Slot.Hat, Rarity.S).Id, 2);
        state.Data.Pity.SinceS = 17;
        state.Data.Pity.Total = 200;
        state.Data.Settings.Locale = Locale.Ja;
        state.Data.Settings.Opacity = 0.8f;
        state.Data.Inspirations.Add(new InspirationRecord { Id = "lost_socks", OcId = oc.Id, At = 123, Option = 1 });

        string json = SaveIO.Serialize(state.Data);
        var back = SaveIO.Deserialize(json);

        Assert.Equal(SaveIO.CurrentVersion, back.Version);
        Assert.Equal(2, back.Ocs.Count);
        Assert.Equal("Mika", back.Ocs[0].Name);
        Assert.Equal("this one", back.Ocs[0].Topic.Claim);
        Assert.Equal(Mode.Row, back.Ocs[0].Mode);
        Assert.Equal(1.4f, back.Ocs[0].Size);
        Assert.Equal(2, back.Ocs[0].UnlockedActs.Count);
        Assert.Single(back.Inventory);
        Assert.Equal(2, back.Inventory[TestWorld.Part(state.Catalog, Slot.Hat, Rarity.S).Id]);
        Assert.Equal(17, back.Pity.SinceS);
        Assert.Equal(Locale.Ja, back.Settings.Locale);
        Assert.Equal(0.8f, back.Settings.Opacity, 3);
        Assert.Single(back.Inspirations);
        Assert.Equal(1, back.Inspirations[0].Option);
        Assert.Contains("\"currencies\"", json); // camelCase on disk
        Assert.Contains("\"mode\": \"row\"", json);
    }

    [Fact]
    public void CustomPieces_SurviveTheRoundTrip()
    {
        var state = TestWorld.State();
        state.AddCustomPart(new PartDef { Name = "custom/star", Slot = Slot.Custom, File = "star.png", Source = ItemSource.Custom, Layer = 20 });
        var back = SaveIO.Deserialize(SaveIO.Serialize(state.Data));
        var piece = Assert.Single(back.CustomParts);
        Assert.Equal("custom/star", piece.Name);
        Assert.Equal(Slot.Custom, piece.Slot);
        Assert.Equal(ItemSource.Custom, piece.Source);
        var again = SaveIO.Deserialize(SaveIO.Serialize(state.Data));
        Assert.Equal(SaveIO.CurrentVersion, again.Version);
    }

    [Fact]
    public void SparseSaves_AreFilledIn()
    {
        var data = SaveIO.Deserialize("{}");
        Assert.Equal(SaveIO.CurrentVersion, data.Version);
        Assert.Empty(data.Ocs);
        Assert.NotNull(data.Settings);
        Assert.Empty(data.CustomParts);
        Assert.Equal(0, data.Currencies.Coins);

        var handEdited = SaveIO.Deserialize("{\"currencies\": {\"coins\": 50}, \"ocs\": [{\"id\": \"oc_a\"}]}");
        Assert.Equal(50, handEdited.Currencies.Coins);
        Assert.Equal("", handEdited.Ocs[0].Name);
        Assert.Empty(handEdited.Ocs[0].Slots);
    }

    [Fact]
    public void BadInput_IsReportedAsSaveFormatException()
    {
        Assert.Throws<SaveFormatException>(() => SaveIO.Deserialize("not json"));
        Assert.Throws<SaveFormatException>(() => SaveIO.Deserialize("[1,2,3]"));
        Assert.Throws<SaveFormatException>(() => SaveIO.Deserialize("{\"currencies\": 5}"));
        Assert.Throws<SaveFormatException>(() => SaveIO.Deserialize("{\"version\": 999}"));
    }

    [Fact]
    public void WriteFile_KeepsThePreviousCopyAsBackup()
    {
        string dir = Path.Combine(Path.GetTempPath(), "desknest-tests-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "save.json");
        try
        {
            var data = TestWorld.State().Data;
            SaveIO.WriteFile(path, data);
            data.Currencies.Coins = 4242;
            SaveIO.WriteFile(path, data);

            Assert.Equal(4242, SaveIO.ReadFile(path).Currencies.Coins);
            Assert.Equal(Balance.StarterCoins, SaveIO.ReadFile(path + ".bak").Currencies.Coins);
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
