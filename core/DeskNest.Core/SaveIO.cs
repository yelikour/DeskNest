using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskNest.Core;

/// <summary>Save file (de)serialization with forward-compatible migrations.</summary>
public static class SaveIO
{
    public const int CurrentVersion = 1;

    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        PropertyNameCaseInsensitive = true,
        IncludeFields = false,
    };

    /// <summary>Upgrade steps from older save versions. Index = version being upgraded from.</summary>
    private static readonly Func<JsonElement, JsonElement>[] Migrations =
    [
        // 0 -> 1: the first public format. Older files only lacked collections, which Normalize() fills in.
        static root => root,
    ];

    public static string Serialize(SaveData data)
    {
        data.Version = CurrentVersion;
        return JsonSerializer.Serialize(data, Options);
    }

    /// <summary>Parse a save, applying migrations. Throws <see cref="SaveFormatException"/> on bad input.</summary>
    public static SaveData Deserialize(string json)
    {
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
        }
        catch (JsonException e)
        {
            throw new SaveFormatException("Save file is not valid JSON.", e);
        }

        if (root.ValueKind != JsonValueKind.Object)
            throw new SaveFormatException("Save file root must be an object.");

        int version = 0;
        if (root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var vi))
            version = vi;
        // A save from a newer build may hold things this one would silently drop; refuse instead of downgrading it.
        if (version > CurrentVersion)
            throw new SaveFormatException($"Save version {version} is newer than this build understands (v{CurrentVersion}).");

        while (version < CurrentVersion)
        {
            var step = Migrations[version];
            root = step(root);
            version++;
        }

        // Stamp the target version before deserializing.
        var obj = new Dictionary<string, JsonElement>();
        foreach (var p in root.EnumerateObject()) obj[p.Name] = p.Value.Clone();
        obj["version"] = JsonSerializer.SerializeToElement(CurrentVersion);
        var merged = JsonSerializer.SerializeToElement(obj);

        try
        {
            var data = merged.Deserialize<SaveData>(Options) ?? throw new SaveFormatException("Save file deserialized to null.");
            Normalize(data);
            return data;
        }
        catch (JsonException e)
        {
            throw new SaveFormatException("Save file does not match the expected shape.", e);
        }
    }

    /// <summary>Fill in anything older or hand-edited saves may have left null.</summary>
    public static void Normalize(SaveData d)
    {
        d.Currencies ??= new Currencies();
        d.Ocs ??= [];
        d.Inventory ??= [];
        d.Discovered ??= [];
        d.Inspirations ??= [];
        d.Stats ??= new Stats();
        d.Settings ??= new Settings();
        d.Guests ??= [];
        d.Pity ??= new PityState();
        d.ClaimedMilestones ??= [];
        d.CustomParts ??= [];
        d.Focus ??= new FocusSession();
        d.Pending ??= [];
        d.Version = CurrentVersion;
        foreach (var oc in d.Ocs)
        {
            oc.Slots ??= [];
            oc.Colors ??= new OcColors();
            oc.Traits ??= [];
            oc.UnlockedActs ??= [];
            oc.UnlockedExpressions ??= [];
            oc.Topic ??= new TopicFields();
            oc.Name ??= "";
        }
    }

    /// <summary>Write to a temp file first, then swap it in so a crash never leaves a half-written save.</summary>
    public static void WriteFile(string path, SaveData data)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(data));
        if (File.Exists(path))
        {
            var bak = path + ".bak";
            File.Copy(path, bak, overwrite: true);
        }
        File.Move(tmp, path, overwrite: true);
    }

    public static SaveData ReadFile(string path)
    {
        var json = File.ReadAllText(path);
        return Deserialize(json);
    }
}

public sealed class SaveFormatException(string message, Exception? inner = null) : Exception(message, inner);
