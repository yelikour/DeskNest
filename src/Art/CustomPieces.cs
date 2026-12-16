using DeskNest.Core;
using Godot;

namespace DeskNest.Art;

/// <summary>Player-uploaded PNGs become pieces: copied into the user folder and indexed like any pack part.</summary>
public static class CustomPieces
{
    /// <summary>Absolute folder for imported images; set at startup by the app.</summary>
    public static string Dir = ProjectSettings.GlobalizePath("user://custom-parts");

    public const int MaxSide = 2048;

    /// <summary>Outcome of <see cref="Import"/>: the new piece, or the i18n key that explains why there is none.</summary>
    public readonly record struct Result(PartDef? Part, string? Error);

    /// <summary>
    /// Copy <paramref name="sourcePath"/> next to the other custom pieces. A full-size canvas is kept pixel for pixel;
    /// anything else is treated as a sticker and set down on the character's origin.
    /// </summary>
    public static Result Import(string sourcePath, Slot slot, Catalog catalog, IReadOnlyCollection<PartDef> existing)
    {
        var img = new Image();
        try
        {
            using var f = FileAccess.Open(sourcePath, FileAccess.ModeFlags.Read);
            if (f != null) img.LoadPngFromBuffer(f.GetBuffer(checked((long)f.GetLength())));
        }
        catch (Exception)
        {
            // Reported below as an unreadable file.
        }
        if (img.IsEmpty()) return new(null, "dressup.custom.badFile");
        if (img.GetWidth() > MaxSide || img.GetHeight() > MaxSide) return new(null, "dressup.custom.tooBig");
        img.Convert(Image.Format.Rgba8);

        ArtPack pack = catalog.Base;
        int side = pack.Width;
        if (img.GetWidth() != side || img.GetHeight() != side)
        {
            float scale = Math.Min(1f, (float)side / Math.Max(img.GetWidth(), img.GetHeight()));
            int w = Math.Max(1, (int)MathF.Round(img.GetWidth() * scale));
            int h = Math.Max(1, (int)MathF.Round(img.GetHeight() * scale));
            img.Resize(w, h, Image.Interpolation.Lanczos);
            var canvas = Image.CreateEmpty(side, side, false, Image.Format.Rgba8);
            canvas.BlendRect(img, new Rect2I(0, 0, w, h), new Vector2I(side / 2 - w / 2, (int)pack.Origin.Y - h));
            img = canvas;
        }

        string name = UniqueName(System.IO.Path.GetFileNameWithoutExtension(sourcePath), existing);
        // Stored relative to the custom folder so the save keeps working if that folder moves.
        string file = name + ".png";
        if (img.SavePng(System.IO.Path.Combine(Dir, file)) != Error.Ok) return new(null, "dressup.custom.saveFailed");

        int layer = slot == Slot.Custom ? 20 : catalog.BySlot[slot].Select(p => p.Layer).DefaultIfEmpty(20).Max();
        return new(new PartDef
        {
            Name = "custom/" + name,
            Slot = slot,
            File = file,
            Rarity = Rarity.N,
            Source = ItemSource.Custom,
            Layer = layer,
        }, null);
    }

    /// <summary>"star", "star-2", "star-3"… built only from characters that are safe in a file name.</summary>
    private static string UniqueName(string raw, IReadOnlyCollection<PartDef> existing)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char ch in raw.Trim().ToLowerInvariant())
            sb.Append(char.IsLetterOrDigit(ch) ? ch : '-');
        string stem = sb.ToString().Trim('-');
        if (stem.Length == 0) stem = "piece";
        if (stem.Length > 40) stem = stem[..40];
        string name = stem;
        for (int n = 2; existing.Any(p => p.Name == "custom/" + name); n++) name = $"{stem}-{n}";
        return name;
    }
}
