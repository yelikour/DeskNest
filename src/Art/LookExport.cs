using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DeskNest.Core;
using Godot;

namespace DeskNest.Art;

/// <summary>
/// Renders chosen outfits to large PNGs on a transparent background, for store artwork.
/// Driven by <c>--render-looks=&lt;dir&gt;</c>; the outfits live in store/looks.json.
/// </summary>
public static class LookExport
{
    private sealed record Entry(string Name, Dictionary<Slot, string> Slots, OcColors? Colors);

    /// <summary>Design pixels per unit: 4 turns the 256 px canvas into a 1024 px master.</summary>
    public const float Scale = 4f;

    /// <summary>A fixed frame around the character so every export shares one canvas.</summary>
    public static readonly Rect2I Frame = new(96, 8, 832, 984);

    public static int Run(PackLoader art, Catalog catalog, string listPath, string outDir)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        };
        var entries = JsonSerializer.Deserialize<List<Entry>>(System.IO.File.ReadAllText(listPath), options) ?? [];
        System.IO.Directory.CreateDirectory(outDir);
        int written = 0;
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Name)) continue;
            var look = catalog.StarterLook();
            foreach (var (slot, leaf) in entry.Slots)
            {
                // Entries name a piece by leaf ("hat/beret"); whichever pack carries it is used.
                var part = catalog.Parts.Values.FirstOrDefault(p => p.Name == leaf && p.Slot == slot)
                    ?? throw new InvalidDataException($"looks.json: no piece '{leaf}' in slot {slot}");
                look[slot] = part.Id;
            }
            var image = art.Compose(catalog.Base, look, entry.Colors ?? new OcColors(), catalog, Scale);
            image = image.GetRegion(Frame);
            image.SavePng(System.IO.Path.Combine(outDir, entry.Name + ".png"));
            written++;
        }
        return written;
    }
}
