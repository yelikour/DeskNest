namespace DeskNest.Core;

/// <summary>Seeded PRNG (xoshiro-style 32-bit). All gameplay randomness goes through this so tests are reproducible.</summary>
public sealed class Rng
{
    private ulong _s;

    public Rng(uint seed)
    {
        _s = seed * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL;
        if (_s == 0) _s = 0x123456789ABCDEFUL;
    }

    public static Rng FromRandom() => new((uint)(Environment.TickCount64 & 0xFFFFFFFF) ^ (uint)(Random.Shared.NextInt64() & 0xFFFFFFFF));

    /// <summary>Uniform double in [0, 1).</summary>
    public double NextDouble()
    {
        _s ^= _s << 13; _s ^= _s >> 7; _s ^= _s << 17;
        return (_s >> 11) * (1.0 / 9007199254740992.0);
    }

    public int Next(int maxExclusive) => (int)(NextDouble() * maxExclusive);

    public int Next(int minInclusive, int maxExclusive) => minInclusive + Next(maxExclusive - minInclusive);

    public bool Chance(double probability) => NextDouble() < probability;

    public T Pick<T>(IReadOnlyList<T> items)
    {
        if (items.Count == 0) throw new InvalidOperationException("Cannot pick from an empty list.");
        return items[Next(items.Count)];
    }

    /// <summary>Weighted pick. Returns -1 if all weights are zero.</summary>
    public int PickIndex(IReadOnlyList<int> weights)
    {
        long total = 0;
        foreach (var w in weights) total += Math.Max(0, w);
        if (total <= 0) return -1;
        long r = (long)(NextDouble() * total);
        for (int i = 0; i < weights.Count; i++)
        {
            r -= Math.Max(0, weights[i]);
            if (r < 0) return i;
        }
        return weights.Count - 1;
    }

    public List<T> Shuffle<T>(IEnumerable<T> items)
    {
        var list = items.ToList();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}

public static class Id
{
    private static readonly char[] Alphabet = "0123456789abcdefghijklmnopqrstuvwxyz".ToCharArray();

    /// <summary>Short unique id, e.g. "oc_k3x9q2m7".</summary>
    public static string New(string prefix)
    {
        Span<char> chars = stackalloc char[10];
        for (int i = 0; i < chars.Length; i++) chars[i] = Alphabet[Random.Shared.Next(Alphabet.Length)];
        return prefix + "_" + new string(chars);
    }
}
