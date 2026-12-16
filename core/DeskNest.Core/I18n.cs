using System.Text;

namespace DeskNest.Core;

/// <summary>
/// Flat key -> text dictionary per locale. Missing keys fall back to English, then to the key itself.
/// Text files live in <c>i18n/&lt;locale&gt;.json</c> and are loaded by the app layer.
/// </summary>
public sealed class I18n
{
    public Locale Locale { get; }
    private readonly IReadOnlyDictionary<string, string> _terms;
    private readonly IReadOnlyDictionary<string, string> _fallback;

    public static string LocaleCode(Locale l) => l switch
    {
        Locale.ZhCN => "zh-CN",
        Locale.ZhTW => "zh-TW",
        Locale.En => "en",
        Locale.Ja => "ja",
        _ => "ko",
    };

    /// <summary>
    /// Map a system or browser locale code onto a supported language. Systems report things like
    /// "en_US", "zh_TW" or "zh_Hant", so the region and script suffixes are read too; anything
    /// unsupported falls back to Simplified Chinese.
    /// </summary>
    public static Locale FromCode(string? code)
    {
        string c = (code ?? "").Trim().ToLowerInvariant().Replace('_', '-');
        if (c.StartsWith("zh", StringComparison.Ordinal))
        {
            bool traditional = c.Contains("tw") || c.Contains("hk") || c.Contains("mo") || c.Contains("hant");
            return traditional ? Locale.ZhTW : Locale.ZhCN;
        }
        if (c.StartsWith("ja", StringComparison.Ordinal)) return Locale.Ja;
        if (c.StartsWith("ko", StringComparison.Ordinal)) return Locale.Ko;
        if (c.StartsWith("en", StringComparison.Ordinal)) return Locale.En;
        return Locale.ZhCN;
    }

    public I18n(Locale locale, IReadOnlyDictionary<string, string> terms, IReadOnlyDictionary<string, string> fallback)
    {
        Locale = locale;
        _terms = terms;
        _fallback = fallback;
    }

    public bool Has(string key) => _terms.ContainsKey(key) || _fallback.ContainsKey(key);

    public string T(string key)
    {
        if (_terms.TryGetValue(key, out var s)) return s;
        if (_fallback.TryGetValue(key, out var f)) return f;
        return key;
    }

    /// <summary>Translate and substitute <c>{placeholders}</c>.</summary>
    public string T(string key, params (string Name, object? Value)[] args)
    {
        var s = T(key);
        if (args.Length == 0 || !s.Contains('{')) return s;
        var sb = new StringBuilder(s);
        foreach (var (name, value) in args) sb.Replace("{" + name + "}", value?.ToString() ?? "");
        return sb.ToString();
    }

    /// <summary>Number of numbered variants for a key, i.e. how many <c>key.0</c>, <c>key.1</c>, ... exist.</summary>
    public int VariantCount(string key)
    {
        int n = 0;
        while (Has($"{key}.{n}")) n++;
        return n;
    }

    /// <summary>
    /// Pick a random variant. Tries <c>key.mood</c> first (mood specific lines), then the generic pool.
    /// Returns null when neither pool exists.
    /// </summary>
    public string? Pick(Rng rng, Oc oc, string key, Mood mood, bool useMood = true)
    {
        if (useMood)
        {
            string moodKey = $"{key}.{mood.ToString().ToLowerInvariant()}";
            if (VariantCount(moodKey) > 0 && (VariantCount(key) == 0 || rng.Chance(0.6)))
                return Fill(rng.Pick(Enumerate(moodKey)), oc, mood);
        }
        if (VariantCount(key) > 0) return Fill(rng.Pick(Enumerate(key)), oc, mood);
        return null;
    }

    private List<string> Enumerate(string key)
    {
        var list = new List<string>();
        int n = 0;
        while (Has($"{key}.{n}")) list.Add($"{key}.{n++}");
        return list;
    }

    /// <summary>Resolve a key and substitute the character's setting-card text plus mood.</summary>
    public string Fill(string key, Oc oc, Mood mood)
    {
        string claim = oc.Topic.Claim.Trim();
        if (claim.Length == 0) claim = T("topic.default.claim");
        string user = oc.Topic.UserCall.Trim();
        if (user.Length == 0) user = T("topic.default.userCall");
        string name = oc.Name.Trim();
        if (name.Length == 0) name = T("oc.unnamed");
        return T(key,
            ("name", name),
            ("claim", claim),
            ("prefix", oc.Topic.Prefix),
            ("suffix", oc.Topic.Suffix),
            ("user", user),
            ("mood", T("mood." + mood.ToString().ToLowerInvariant())),
            ("level", oc.Level));
    }
}
