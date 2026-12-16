using Godot;

namespace DeskNest.App;

/// <summary>
/// Tiny synthesised sound effects: no audio files, just a few sine blips generated at start-up.
/// </summary>
public sealed partial class Sfx : Node
{
    public enum Kind { Click, Pat, Coin, Gem, Treat, Idea, LevelUp, Capsule }

    private const int Rate = 22050;
    private readonly Dictionary<Kind, AudioStreamWav> _sounds = [];
    private readonly AudioStreamPlayer[] _voices;
    private int _next;
    private bool _mute;

    public Sfx()
    {
        // A handful of voices so overlapping blips don't cut each other off.
        _voices = new AudioStreamPlayer[4];
        for (int i = 0; i < _voices.Length; i++)
        {
            _voices[i] = new AudioStreamPlayer { VolumeDb = -10 };
            AddChild(_voices[i]);
        }
        foreach (Kind k in Enum.GetValues<Kind>()) _sounds[k] = Render(k);
    }

    public bool Mute
    {
        get => _mute;
        set
        {
            _mute = value;
            if (value)
                foreach (var v in _voices) v.Stop();
        }
    }

    public void Play(Kind kind)
    {
        if (_mute || !_sounds.TryGetValue(kind, out var stream)) return;
        var voice = _voices[_next++ % _voices.Length];
        voice.Stop();
        voice.Stream = stream;
        voice.Play();
    }

    /// <summary>A tone sweep with a fast attack and exponential decay.</summary>
    private static short[] Tone(double fromHz, double toHz, double seconds, double volume = 0.5)
    {
        int n = (int)(seconds * Rate);
        var samples = new short[n];
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / n;
            double hz = fromHz + (toHz - fromHz) * t;
            phase += 2 * Math.PI * hz / Rate;
            double env = Math.Min(1, i / (Rate * 0.004)) * Math.Exp(-4.2 * t);
            double wave = Math.Sin(phase) + 0.25 * Math.Sin(2 * phase);
            samples[i] = (short)(Math.Clamp(wave * env * volume, -1, 1) * short.MaxValue);
        }
        return samples;
    }

    private static short[] Concat(params short[][] parts)
    {
        var all = new List<short>();
        foreach (var p in parts) all.AddRange(p);
        return all.ToArray();
    }

    private static AudioStreamWav Render(Kind kind) => new()
    {
        Format = AudioStreamWav.FormatEnum.Format16Bits,
        MixRate = Rate,
        Stereo = false,
        Data = ToBytes(kind switch
        {
            Kind.Click => Tone(900, 700, 0.05, 0.35),
            Kind.Pat => Concat(Tone(660, 660, 0.06, 0.4), Tone(880, 990, 0.09, 0.4)),
            Kind.Coin => Concat(Tone(1318, 1318, 0.06, 0.4), Tone(1760, 1760, 0.16, 0.4)),
            Kind.Gem => Concat(Tone(880, 880, 0.06, 0.35), Tone(1108, 1108, 0.06, 0.35), Tone(1318, 1318, 0.14, 0.35)),
            Kind.Treat => Tone(420, 780, 0.14, 0.4),
            Kind.Idea => Concat(Tone(988, 988, 0.05, 0.35), Tone(1318, 1976, 0.18, 0.35)),
            Kind.LevelUp => Concat(Tone(784, 784, 0.08, 0.4), Tone(988, 988, 0.08, 0.4), Tone(1175, 1175, 0.08, 0.4), Tone(1568, 1568, 0.22, 0.45)),
            _ => Tone(220, 640, 0.12, 0.45),
        }),
    };

    private static byte[] ToBytes(short[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return bytes;
    }
}
