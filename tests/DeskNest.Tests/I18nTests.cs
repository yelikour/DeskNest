using DeskNest.Core;
using Xunit;

namespace DeskNest.Tests;

public class I18nTests
{
    private static Dictionary<string, string> Card() => new()
    {
        ["line.hi.0"] = "{prefix}{claim} says hi to {user}{suffix}",
        ["line.hi.1"] = "{name} is here",
        ["line.plain"] = "{claim} says hi to {user}",
        ["line.name"] = "I am {name}",
        ["topic.default.claim"] = "I",
        ["topic.default.userCall"] = "you",
        ["oc.unnamed"] = "buddy",
    };

    [Fact]
    public void MissingKeys_FallBackToEnglish_ThenToTheKeyItself()
    {
        var i18n = new I18n(Locale.ZhCN, new Dictionary<string, string> { ["a"] = "甲" }, new Dictionary<string, string> { ["b"] = "bee" });
        Assert.Equal("甲", i18n.T("a"));
        Assert.Equal("bee", i18n.T("b"));
        Assert.Equal("missing.key", i18n.T("missing.key"));
        Assert.False(i18n.Has("missing.key"));
        Assert.Equal(Locale.ZhCN, i18n.Locale);
    }

    [Fact]
    public void Placeholders_AreSubstituted()
    {
        var i18n = new I18n(Locale.En, new Dictionary<string, string> { ["k"] = "{a} and {b}!" }, new Dictionary<string, string>());
        Assert.Equal("1 and 2!", i18n.T("k", ("a", 1), ("b", "2"), ("unused", 9)));
        Assert.Equal(" and {b}!", i18n.T("k", ("a", null)));
        Assert.Equal("{a} and {b}!", i18n.T("k"));
        Assert.Equal("plain", i18n.T("plain", ("a", 1)));
    }

    [Fact]
    public void Pick_FillsInTheBuddysWords()
    {
        var terms = Card();
        var i18n = new I18n(Locale.En, terms, terms);
        var oc = new Oc
        {
            Id = "oc_1",
            Name = "Mika",
            Topic = new TopicFields { Claim = "this one", UserCall = "boss", Prefix = "[", Suffix = "!" },
        };
        Assert.Equal(2, i18n.VariantCount("line.hi"));
        Assert.Equal(0, i18n.VariantCount("line.nope"));
        Assert.Null(i18n.Pick(new Rng(1), oc, "line.nope", Mood.Neutral));

        var seen = new HashSet<string>();
        for (uint seed = 1; seed <= 50; seed++) seen.Add(i18n.Pick(new Rng(seed), oc, "line.hi", Mood.Neutral)!);
        Assert.Contains("[this one says hi to boss!", seen);
        Assert.Contains("Mika is here", seen);
        Assert.All(seen, s => Assert.DoesNotContain("{", s));
        Assert.Equal("[this one says hi to boss!", i18n.Fill("line.hi.0", oc, Mood.Neutral));
    }

    [Fact]
    public void Fill_UsesDefaultsForBlankSettingCards()
    {
        var terms = Card();
        var i18n = new I18n(Locale.En, terms, terms);
        var oc = new Oc { Id = "x", Name = "  ", Topic = new TopicFields { Claim = " ", UserCall = "" } };
        Assert.Equal("I says hi to you", i18n.Fill("line.plain", oc, Mood.Happy));
        Assert.Equal("I am buddy", i18n.Fill("line.name", oc, Mood.Happy));
    }

    [Fact]
    public void MoodSpecificLines_AreChosenSomeOfTheTime()
    {
        var i18n = TestWorld.English();
        var oc = new Oc { Id = "oc_1", Name = "Mika" };
        // Compare filled text with filled text: every template gets the buddy's words substituted.
        var happy = Enumerable.Range(0, i18n.VariantCount("line.idle.happy")).Select(i => i18n.Fill($"line.idle.happy.{i}", oc, Mood.Happy)).ToHashSet();
        var plain = Enumerable.Range(0, i18n.VariantCount("line.idle")).Select(i => i18n.Fill($"line.idle.{i}", oc, Mood.Happy)).ToHashSet();
        Assert.NotEmpty(happy);
        Assert.NotEmpty(plain);

        var seen = new HashSet<string>();
        for (uint seed = 1; seed <= 300; seed++) seen.Add(i18n.Pick(new Rng(seed), oc, "line.idle", Mood.Happy)!);
        Assert.True(seen.Overlaps(happy));
        Assert.True(seen.Overlaps(plain));
        Assert.True(seen.All(s => happy.Contains(s) || plain.Contains(s)));
        Assert.All(seen, s => Assert.DoesNotContain("{", s));
    }

    [Fact]
    public void LinePools_ExistForEveryInteraction()
    {
        var i18n = TestWorld.English();
        foreach (string pool in new[] { "line.create", "line.idle", "line.pet", "line.poke", "line.feed" })
        {
            Assert.True(i18n.VariantCount(pool) >= 3, pool);
            for (uint seed = 1; seed <= 40; seed++)
            {
                string? line = i18n.Pick(new Rng(seed), new Oc { Id = "o", Name = "Mika" }, pool, (Mood)(seed % 8));
                Assert.NotNull(line);
                Assert.DoesNotContain("{", line);
            }
        }
        Assert.DoesNotContain("{", i18n.Fill("line.welcome", new Oc { Id = "o", Name = "Mika" }, Mood.Happy));
    }

    [Theory]
    [InlineData("zh_cn", Locale.ZhCN)]
    [InlineData("zh-CN", Locale.ZhCN)]
    [InlineData("zh_tw", Locale.ZhTW)]
    [InlineData("zh-HK", Locale.ZhTW)]
    [InlineData("zh-hant", Locale.ZhTW)]
    [InlineData("en_US", Locale.En)]
    [InlineData("EN", Locale.En)]
    [InlineData("ja", Locale.Ja)]
    [InlineData("ko_KR", Locale.Ko)]
    [InlineData("", Locale.ZhCN)]
    [InlineData("fr_FR", Locale.ZhCN)]
    [InlineData(null, Locale.ZhCN)]
    public void SystemLocaleCodes_MapToSupportedLocales(string? code, Locale expected) => Assert.Equal(expected, I18n.FromCode(code));

    [Fact]
    public void EveryLocale_RoundTripsThroughItsCode()
    {
        foreach (var locale in Enum.GetValues<Locale>())
            Assert.Equal(locale, I18n.FromCode(I18n.LocaleCode(locale)));
    }

    [Fact]
    public void EveryLocale_CoversExactlyTheSameKeys()
    {
        var en = TestWorld.Terms("en");
        Assert.NotEmpty(en);
        Assert.All(en.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
        foreach (var locale in TestWorld.LocaleFiles())
        {
            var other = TestWorld.Terms(locale);
            Assert.Equal(en.Keys.OrderBy(k => k, StringComparer.Ordinal), other.Keys.OrderBy(k => k, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void CoreScreensAndErrors_HaveAllTheirStrings()
    {
        var terms = TestWorld.Terms("en");
        string[] tabs = ["buddies", "dressup", "capsule", "craft", "inventory", "collection", "personality", "visits", "settings"];
        var essential = new List<string>
        {
            "app.name", "oc.unnamed", "oc.defaultName", "studio.open", "gift.claim", "sign.today", "visit.message", "guest.unnamed",
            "line.welcome", "line.offline", "line.sample", "topic.default.claim", "topic.default.userCall",
        };
        essential.AddRange(tabs.Select(t => "tab." + t));
        essential.AddRange(Catalog.AllSlots.Select(Catalog.SlotKey));
        essential.AddRange(Catalog.Categories.Select(c => Catalog.CategoryKey(c.Id)));
        essential.AddRange(Catalog.AllTraits.Select(Catalog.TraitKey));
        essential.AddRange(Catalog.Acts.Select(a => Catalog.ActKey(a.Id)));
        essential.AddRange(Catalog.Expressions.Select(e => Catalog.ExpressionKey(e.Id)));
        essential.AddRange(Enum.GetValues<Mood>().Select(m => "mood." + m.ToString().ToLowerInvariant()));
        essential.AddRange(Enum.GetValues<Mode>().Select(Catalog.ModeKey));
        essential.AddRange(Catalog.Rarities.Select(Catalog.RarityKey));
        essential.AddRange(Enum.GetValues<TintChannel>().Where(c => c != TintChannel.None).Select(c => "palette." + c.ToString().ToLowerInvariant()));
        // Every reason the game state can raise must be sayable to the player.
        essential.AddRange(new[]
        {
            "error.ocNotFound", "error.tooManyOcs", "error.tooManyActive", "error.notOwned", "error.copyInUse", "error.noSkillPoints",
            "error.noGems", "error.noneToDismantle", "error.notEnoughShards", "error.cannotSynthesize", "error.maxRarity",
            "error.needThree", "error.noUpgrade", "error.noCoins", "error.noTreats", "error.noInspiration", "error.focusRunning",
            "error.itemNotFound",
        });
        Assert.All(essential, key => Assert.True(terms.ContainsKey(key), key));
    }
}
