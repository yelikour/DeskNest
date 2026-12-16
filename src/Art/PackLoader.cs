
using System.Text.Json;
using DeskNest.Core;
using Godot;

namespace DeskNest.Art;

/// <summary>
/// Finds art packs on disk, reads their manifests and turns parts into textures.
/// One texture per (part, colour combination); SVG colour tokens are resolved per character.
/// </summary>
public sealed class PackLoader
{
    /// <summary>SVG parts are rasterized at this multiple of their canvas, then scaled by the rig.</summary>
    public const float RasterScale = 1.0f;
    private const int MaxCachedTextures = 600;

    private readonly Dictionary<string, Texture2D> _cache = [];
    private readonly LinkedList<string> _lru = [];
    private readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// Pack folders that exist, in load order (first one is the base pack): the project's own
    /// <c>assets/packs</c>, the <c>packs</c> folder next to an exported executable, then the
    /// player's <c>user://packs</c>.
    /// </summary>
    public IReadOnlyList<string> FindPackDirs()
    {
        var roots = new List<string> { "res://assets/packs" };
        // Exported builds ship art as plain files beside the executable: Godot's exporter cannot see
        // into the .gdignore'd project folder, and plain files are what players replace when modding.
        if (!OS.HasFeature("editor") && System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) is { Length: > 0 } exeDir)
            roots.Add(System.IO.Path.Combine(exeDir, "packs"));
        roots.Add("user://packs");
        var dirs = new List<string>();
        foreach (var root in roots)
        {
            if (!DirAccess.DirExistsAbsolute(root)) continue;
            using var d = DirAccess.Open(root);
            if (d == null) continue;
            foreach (var name in d.GetDirectories())
            {
                if (name.StartsWith('.')) continue;
                string full = root.PathJoin(name);
                if (FileAccess.FileExists(full.PathJoin("pack.json"))) dirs.Add(full);
            }
        }
        // Bundled packs first so the base pack stays stable; keep the order stable across runs.
        return dirs.OrderBy(p => p.StartsWith("res://") ? 0 : 1).ThenBy(p => p, StringComparer.Ordinal).ToList();
    }

    public ArtPack? LoadManifest(string dir, Action<string>? warn = null)
    {
        var path = dir.PathJoin("pack.json");
        try
        {
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            if (f == null) return null;
            var pack = JsonSerializer.Deserialize<ArtPack>(f.GetAsText(), _json);
            if (pack == null || pack.Format != 1 || string.IsNullOrEmpty(pack.Id) || pack.Parts.Count == 0)
            {
                warn?.Invoke($"Ignoring pack at {path}: malformed manifest.");
                return null;
            }
            return pack;
        }
        catch (Exception e)
        {
            warn?.Invoke($"Ignoring pack at {path}: {e.Message}");
            return null;
        }
    }

    /// <summary>Load every pack whose id is not already taken.</summary>
    public (List<ArtPack> Packs, List<string> Warnings) LoadAll()
    {
        var packs = new List<ArtPack>();
        var warnings = new List<string>();
        foreach (var dir in FindPackDirs())
        {
            var pack = LoadManifest(dir, m => warnings.Add(m));
            if (pack == null) continue;
            if (packs.Any(p => p.Id == pack.Id))
            {
                warnings.Add($"Skipping pack '{pack.Id}' at {dir}: another pack with that id is already loaded.");
                continue;
            }
            _packDirs[pack.Id] = dir;
            packs.Add(pack);
        }
        if (packs.Count == 0) throw new InvalidOperationException("No art pack found. The bundled 'default' pack is missing.");
        return (packs, warnings);
    }

    // ---- colours -------------------------------------------------------------------

    private static string Hex(Color c) => "#" + c.ToHtml(false);

    /// <summary>Token table for one character: the four channels and their dark outline variants.</summary>
    public Dictionary<string, string> ColorTable(ArtPack pack, OcColors colors)
    {
        var pal = pack.Palettes;
        string Pick(IReadOnlyList<string> list, int i) => list.Count == 0 ? "#8a8a8a" : list[Math.Clamp(i, 0, list.Count - 1)];
        var t = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (ch, list, idx) in new[]
        {
            ("skin", pal.Skin, colors.Skin), ("hair", pal.Hair, colors.Hair),
            ("eye", pal.Eye, colors.Eye), ("accent", pal.Accent, colors.Accent),
        })
        {
            var c = Color.FromHtml(Pick(list, idx));
            t[ch] = Hex(c);
            t[ch + "Dark"] = Hex(c.Darkened(0.28f));
        }
        return t;
    }

    public static string ResolveTokens(string svg, TintChannel tint, IReadOnlyDictionary<string, string> table)
    {
        foreach (var (k, v) in table) svg = svg.Replace("{{" + k + "}}", v);
        string ch = tint switch
        {
            TintChannel.Skin => "skin", TintChannel.Hair => "hair", TintChannel.Eye => "eye",
            TintChannel.Accent => "accent", _ => "",
        };
        svg = svg.Replace("{{tintDark}}", ch.Length == 0 ? "#5e5e5e" : table[ch + "Dark"]);
        svg = svg.Replace("{{tint}}", ch.Length == 0 ? "#8a8a8a" : table[ch]);
        return svg;
    }

    // ---- textures ------------------------------------------------------------------

    private Texture2D Cached(string key, Func<Texture2D> make)
    {
        if (_cache.TryGetValue(key, out var t))
        {
            _lru.Remove(key);
            _lru.AddLast(key);
            return t;
        }
        var tex = make();
        _cache[key] = tex;
        _lru.AddLast(key);
        while (_cache.Count > MaxCachedTextures)
        {
            var oldest = _lru.First!.Value;
            _lru.RemoveFirst();
            if (_cache.Remove(oldest, out var old)) old.Dispose();
        }
        return tex;
    }

    private string Key(string id, ArtPack pack, OcColors colors) =>
        $"{id}|{pack.Id}|{colors.Skin}.{colors.Hair}.{colors.Eye}.{colors.Accent}";

    public Texture2D Part(PartDef part, ArtPack pack, OcColors colors)
    {
        string key = Key(part.Id, pack, colors);
        return Cached(key, () => LoadFile(DirFor(part, pack), part.File, part.Tint, ColorTable(pack, colors), part.TintMask, pack.Width));
    }

    public Texture2D Expression(ArtPack pack, string id, OcColors colors) =>
        Cached(Key("expr:" + id, pack, colors), () => LoadFile(packDir(pack), pack.Expressions[id], TintChannel.Eye, ColorTable(pack, colors), null, pack.Width));

    public Texture2D Prop(ArtPack pack, string id) =>
        Cached($"{pack.Id}|prop:{id}", () => LoadFile(packDir(pack), pack.Props[id], TintChannel.None, new Dictionary<string, string>(), null, pack.Width));

    public Texture2D Emote(ArtPack pack, string id) =>
        Cached($"{pack.Id}|emote:{id}", () => LoadFile(packDir(pack), pack.Emotes[id], TintChannel.None, new Dictionary<string, string>(), null, pack.Width));

    /// <summary>Directory a pack was loaded from, by id.</summary>
    private string packDir(ArtPack pack) => _packDirs.TryGetValue(pack.Id, out var d) ? d : "res://assets/packs/" + pack.Id;

    /// <summary>Folder holding a part's file: its pack, or the custom-pieces folder for player uploads.</summary>
    private string DirFor(PartDef part, ArtPack pack) =>
        part.Source == ItemSource.Custom && _packDirs.TryGetValue("custom", out var custom) ? custom : packDir(pack);

    private readonly Dictionary<string, string> _packDirs = [];

    public void RegisterPackDir(string packId, string dir) => _packDirs[packId] = dir;

    // ---- thumbnails ----------------------------------------------------------------

    /// <summary>Thumbnails show the piece worn by the starter character, so silhouettes read at a glance.</summary>
    public const float ThumbScale = 0.5f;

    private static readonly SlotGroup[] DrawOrder = [SlotGroup.Back, SlotGroup.Body, SlotGroup.ArmL, SlotGroup.ArmR, SlotGroup.Head, SlotGroup.Front];
    private readonly Dictionary<string, Image> _images = [];
    private readonly Dictionary<string, Texture2D> _thumbs = [];
    private OcColors? _thumbColors;

    public Texture2D Thumbnail(PartDef part, ArtPack pack, Catalog catalog)
    {
        string key = part.Id;
        if (_thumbs.TryGetValue(key, out var t)) return t;
        var look = catalog.StarterLook();
        look[part.Slot] = part.Id;
        var img = Compose(pack, look, _thumbColors ??= new OcColors(), catalog, ThumbScale);
        var tex = ImageTexture.CreateFromImage(img);
        _thumbs[key] = tex;
        return tex;
    }

    /// <summary>Rasterize a whole look into one image (also used by the "export PNG" action).</summary>
    public Image Compose(ArtPack pack, IReadOnlyDictionary<Slot, string> look, OcColors colors, Catalog catalog, float scale)
    {
        int side = (int)Math.Round(pack.Width * scale);
        var canvas = Image.CreateEmpty(side, side, false, Image.Format.Rgba8);
        var table = ColorTable(pack, colors);
        foreach (var group in DrawOrder)
        {
            var items = new List<(PartDef Part, bool Mirrored)>();
            foreach (var (slot, id) in look)
            {
                if (Catalog.GroupOf(slot) != group || catalog.Find(id) is not { } p) continue;
                items.Add((p, false));
                if (group == SlotGroup.ArmL)
                {
                    if (slot == Slot.ArmL && !look.ContainsKey(Slot.ArmR)) items.Add((p, true));
                    if (slot == Slot.Sleeves) items.Add((p, true));
                }
            }
            foreach (var (part, mirrored) in items.OrderBy(x => x.Part.Layer))
            {
                var src = Rasterize(pack, part, table, scale);
                if (mirrored) src = src.Duplicate() as Image ?? src;
                if (mirrored) src.FlipX();
                canvas.BlendRect(src, new Rect2I(0, 0, src.GetWidth(), src.GetHeight()), Vector2I.Zero);
            }
        }
        return canvas;
    }

    /// <summary>An RGBA image of one part with tokens resolved, cached per file and colour set.</summary>
    public Image Rasterize(ArtPack pack, PartDef part, IReadOnlyDictionary<string, string> table, float scale)
    {
        string key = $"{part.Id}|{scale}|{string.Join(",", table.OrderBy(kv => kv.Key).Select(kv => kv.Value))}";
        if (_images.TryGetValue(key, out var cached)) return cached;
        string path = System.IO.Path.IsPathRooted(part.File) || part.File.StartsWith("res://") || part.File.StartsWith("user://")
            ? part.File
            : DirFor(part, pack).PathJoin(part.File);
        var bytes = ReadAll(path);
        var img = new Image();
        if (path.GetExtension().ToLowerInvariant() == "svg")
            img.LoadSvgFromBuffer(ResolveTokens(bytes.GetStringFromUtf8(), part.Tint, table).ToUtf8Buffer(), scale);
        else
            img.LoadPngFromBuffer(bytes);
        _images[key] = img;
        if (_images.Count > 1200) _images.Clear();
        return img;
    }

    // ---- file access ---------------------------------------------------------------

    private Texture2D LoadFile(string dir, string rel, TintChannel tint, Dictionary<string, string> table, string? tintMask, int canvasWidth)
    {
        string path = rel.StartsWith("res://", StringComparison.Ordinal) || rel.StartsWith("user://", StringComparison.Ordinal) || System.IO.Path.IsPathRooted(rel)
            ? rel
            : dir.PathJoin(rel);
        var bytes = ReadAll(path);
        var img = new Image();
        if (path.GetExtension().ToLowerInvariant() == "svg")
        {
            string svg = ResolveTokens(bytes.GetStringFromUtf8(), tint, table);
            img.LoadSvgFromBuffer(svg.ToUtf8Buffer(), RasterScale);
        }
        else
        {
            Error err = img.LoadPngFromBuffer(bytes);
            if (err != Error.Ok) throw new InvalidOperationException($"Cannot load image {path} ({err}).");
            if (tintMask != null && tint != TintChannel.None)
            {
                var mask = new Image();
                mask.LoadPngFromBuffer(ReadAll(tintMask.StartsWith("res://") || System.IO.Path.IsPathRooted(tintMask) ? tintMask : dir.PathJoin(tintMask)));
                ApplyTintMask(img, mask, Color.FromHtml(table[tint switch
                {
                    TintChannel.Skin => "skin", TintChannel.Hair => "hair", TintChannel.Eye => "eye", _ => "accent",
                }]));
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static byte[] ReadAll(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) throw new System.IO.FileNotFoundException($"Cannot open {path}.");
        return f.GetBuffer(checked((long)f.GetLength()));
    }

    /// <summary>
    /// Recolour the area marked by a tint mask: mask alpha is coverage, mask grey level is a shading
    /// multiplier (50 % grey leaves the palette colour unchanged).
    /// </summary>
    public static void ApplyTintMask(Image img, Image mask, Color tint)
    {
        if (img.GetWidth() != mask.GetWidth() || img.GetHeight() != mask.GetHeight()) return;
        for (int y = 0; y < img.GetHeight(); y++)
        {
            for (int x = 0; x < img.GetWidth(); x++)
            {
                var m = mask.GetPixel(x, y);
                if (m.A <= 0.003f) continue;
                float shade = (m.R + m.G + m.B) / 3f / 0.5f;
                var b = img.GetPixel(x, y);
                var recolored = new Color(tint.R * shade, tint.G * shade, tint.B * shade, b.A);
                img.SetPixel(x, y, b.Lerp(recolored, m.A));
            }
        }
    }

    public void ClearCache()
    {
        foreach (var t in _cache.Values) t.Dispose();
        _cache.Clear();
        _lru.Clear();
    }
}
