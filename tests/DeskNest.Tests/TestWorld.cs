using System.Text.Json;
using DeskNest.Core;

namespace DeskNest.Tests;

/// <summary>
/// A deterministic world: a synthetic art pack with every slot and rarity, the real English strings
/// from the repository, a controllable clock and a seeded generator.
/// </summary>
internal static class TestWorld
{
    public static FakeClock Clock() => new();

    public static ArtPack Pack(bool withGacha = true)
    {
        var parts = new List<PartDef>();
        foreach (var slot in DeskNest.Core.Catalog.AllSlots)
        {
            if (slot == Slot.Custom) continue;
            foreach (var rarity in withGacha ? DeskNest.Core.Catalog.Rarities : [])
            {
                parts.Add(new PartDef
                {
                    Name = $"{slot}-{rarity}".ToLowerInvariant(),
                    Slot = slot,
                    File = "parts.svg",
                    Rarity = rarity,
                    Source = ItemSource.Gacha,
                    Layer = 10,
                });
            }
            if (Balance.RequiredSlots.Contains(slot))
            {
                parts.Add(new PartDef
                {
                    Name = $"starter-{slot}".ToLowerInvariant(),
                    Slot = slot,
                    File = "parts.svg",
                    Rarity = Rarity.N,
                    Source = ItemSource.Starter,
                    Starter = true,
                    Layer = 10,
                });
            }
        }
        return new ArtPack
        {
            Id = "test",
            Name = "Test Pack",
            Parts = parts,
            Palettes = new Palettes { Skin = ["#ffffff", "#eeeeee", "#dddddd"], Hair = ["#111111", "#222222"], Eye = ["#336699", "#009933"], Accent = ["#ff8800"] },
        };
    }

    public static Catalog Catalog() => new([Pack()]);

    public static PartDef Part(Catalog catalog, Slot slot, Rarity rarity) =>
        catalog.Parts.Values.First(p => p.Slot == slot && p.Rarity == rarity && p.Source == ItemSource.Gacha);

    public static GameState State(FakeClock? clock = null, uint seed = 1, IReadOnlyList<InspirationDef>? inspirations = null, Edition edition = Edition.Full)
    {
        clock ??= Clock();
        var catalog = Catalog();
        var i18n = English();
        var save = GameState.NewSave(catalog, clock, n => i18n.T("oc.defaultName", ("n", n)));
        return new GameState(save, catalog, i18n, clock, new Rng(seed), inspirations ?? [], edition);
    }

    /// <summary>Collect everything the state emits from now on.</summary>
    public static List<GameEvent> Capture(GameState state)
    {
        var events = new List<GameEvent>();
        state.Emitted += batch => events.AddRange(batch);
        return events;
    }

    // ---- real strings ----------------------------------------------------------------------

    public static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "i18n", "en.json"))) return dir.FullName;
        throw new DirectoryNotFoundException("Could not locate the repository root (i18n/en.json).");
    }

    public static I18n English() => new(Locale.En, Terms("en"), Terms("en"));

    /// <summary>Strings exactly as the app merges them: the locale file, then the page fragments it is missing.</summary>
    public static Dictionary<string, string> Terms(string locale)
    {
        string root = RepoRoot();
        var terms = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root, "i18n", locale + ".json")))!;
        foreach (var file in Directory.GetFiles(Path.Combine(root, "i18n", "pages"), "*.json").Order(StringComparer.Ordinal))
        {
            var table = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(file))!;
            foreach (var (key, byLocale) in table)
            {
                if (terms.ContainsKey(key)) continue;
                if (byLocale.TryGetValue(locale, out var text) || byLocale.TryGetValue("en", out text)) terms[key] = text;
            }
        }
        return terms;
    }

    public static List<string> LocaleFiles() =>
        Directory.GetFiles(Path.Combine(RepoRoot(), "i18n"), "*.json")
            .Select(file => Path.GetFileNameWithoutExtension(file))
            .Where(name => name is not null)
            .Select(name => name!)
            .Order(StringComparer.Ordinal)
            .ToList();
}
