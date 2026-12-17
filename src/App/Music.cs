using Godot;

namespace DeskNest.App;

/// <summary>
/// Background music with no audio files: a short lo-fi loop (soft chords, a round bass, brushed
/// drums and a few pentatonic notes) is synthesised once on a worker thread and then played
/// seamlessly. Every note's tail wraps around the loop point, so the loop has no seam.
/// </summary>
public sealed partial class Music : Node
{
    private const int Rate = 32000;
    private const double Bpm = 74;
    private const int Bars = 8;
    private const double Beat = 60.0 / Bpm;
    private static readonly double Seconds = Bars * 4 * Beat;

    private readonly AudioStreamPlayer _player = new() { VolumeDb = -7 };
    private System.Threading.Tasks.Task<byte[]?>? _rendering;
    private bool _wanted;
    private bool _ready;

    public Music()
    {
        AddChild(_player);
        _rendering = System.Threading.Tasks.Task.Run(Render);
    }

    /// <summary>Whether music should be playing. Takes effect as soon as the loop has been rendered.</summary>
    public bool Enabled
    {
        get => _wanted;
        set
        {
            _wanted = value;
            Apply();
        }
    }

    public bool IsPlaying => _player.Playing;

    /// <summary>True once the loop is rendered and loaded into the player.</summary>
    public bool IsReady => _ready && _player.Stream != null;

    /// <summary>Block until the loop exists; a recording needs the soundtrack ready before its first frame.</summary>
    public void WaitUntilRendered() => _rendering?.Wait();

    /// <summary>Write the loop as a 16-bit stereo WAV; used by automation to inspect the music.</summary>
    public void ExportWav(string path)
    {
        byte[] pcm = _player.Stream is AudioStreamWav wav ? wav.Data : [];
        int byteRate = Rate * 4;
        var header = new List<byte>();
        void Text(string s) => header.AddRange(System.Text.Encoding.ASCII.GetBytes(s));
        void Int(int v) => header.AddRange(BitConverter.GetBytes(v)); // WAV is little-endian, as is every platform we ship on
        void Short(int v) => header.AddRange(BitConverter.GetBytes((short)v));
        Text("RIFF"); Int(36 + pcm.Length); Text("WAVE"); Text("fmt "); Int(16); Short(1); Short(2);
        Int(Rate); Int(byteRate); Short(4); Short(16); Text("data"); Int(pcm.Length);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? "");
        System.IO.File.WriteAllBytes(path, [.. header, .. pcm]);
    }

    public override void _Process(double delta)
    {
        if (_ready || _rendering is not { IsCompleted: true } task) return;
        _ready = true;
        if (task.Exception != null)
        {
            GD.PushWarning($"Music could not be rendered: {task.Exception.GetBaseException().Message}");
            return;
        }
        var stream = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Stereo = true,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward,
            Data = task.Result,
        };
        stream.LoopEnd = (task.Result?.Length ?? 0) / 4; // frames: two channels of two bytes
        _player.Stream = stream;
        Apply();
    }

    private void Apply()
    {
        if (!_ready || _player.Stream == null) return;
        if (_wanted && !_player.Playing) _player.Play();
        else if (!_wanted && _player.Playing) _player.Stop();
    }

    // ---- synthesis -------------------------------------------------------------------------

    private static double Hertz(int midi) => 440.0 * Math.Pow(2.0, (midi - 69) / 12.0);

    /// <summary>Chord tones per bar (MIDI numbers) and the bass root two octaves below.</summary>
    private static readonly int[][] Chords =
    [
        [53, 57, 60, 64], // Fmaj7
        [52, 55, 59, 62], // Em7
        [50, 53, 57, 60], // Dm7
        [48, 52, 55, 59], // Cmaj7
        [57, 60, 64, 67], // Am7
        [50, 53, 57, 60], // Dm7
        [55, 59, 62, 65], // G7
        [48, 52, 55, 59], // Cmaj7
    ];

    /// <summary>Melody: (bar, beat, MIDI note, length in beats). A sparse pentatonic line with room to breathe.</summary>
    private static readonly (int Bar, double Beat, int Note, double Length)[] Melody =
    [
        (0, 2.0, 76, 0.9), (0, 3.5, 74, 0.5),
        (1, 1.0, 72, 1.6),
        (2, 2.5, 69, 0.6), (2, 3.0, 72, 0.8),
        (3, 1.5, 67, 1.8),
        (4, 2.0, 76, 0.9), (4, 3.5, 79, 0.5),
        (5, 1.0, 74, 0.8), (5, 2.5, 76, 0.9),
        (6, 1.5, 74, 2.0),
    ];

    private static byte[]? Render()
    {
        int frames = (int)Math.Round(Seconds * Rate);
        var left = new float[frames];
        var right = new float[frames];
        var mix = new float[frames];
        var rng = new Random(20261217);

        // Lo-fi swing: off-beat eighths arrive a little late.
        double Swung(double beat) => beat + (Math.Abs(beat - Math.Round(beat)) > 0.01 ? 0.07 : 0);

        void Add(float[] buffer, int start, float[] tail, double gain)
        {
            for (int i = 0; i < tail.Length; i++)
            {
                int index = (start + i) % frames;
                buffer[index] += (float)(tail[i] * gain);
            }
        }

        // Chords: an electric-piano-ish tone, two slightly detuned voices spread across the stereo field.
        for (int bar = 0; bar < Bars; bar++)
        {
            foreach (var (beat, length, gain) in new[] { (0.0, 2.4, 0.9), (2.5, 1.4, 0.6) })
            {
                for (int noteIndex = 0; noteIndex < Chords[bar].Length; noteIndex++)
                {
                    double hz = Hertz(Chords[bar][noteIndex]);
                    int start = (int)Math.Round(((bar * 4 + beat) * Beat) * Rate) + noteIndex * 90; // a soft strum
                    int lengthSamples = (int)(length * Beat * Rate);
                    var tailL = new float[lengthSamples];
                    var tailR = new float[lengthSamples];
                    for (int i = 0; i < lengthSamples; i++)
                    {
                        double t = (double)i / Rate;
                        double phase = 2 * Math.PI * hz * t;
                        double envelope = Math.Min(1, i / (Rate * 0.006)) * Math.Exp(-t / (0.75 * length / 2.4));
                        double voiceA = Math.Sin(phase) + 0.32 * Math.Sin(2 * phase) + 0.10 * Math.Sin(3 * phase);
                        double voiceB = Math.Sin(phase * 1.0019) + 0.32 * Math.Sin(2.01 * phase);
                        tailL[i] = (float)(envelope * (voiceA * 0.75 + voiceB * 0.60));
                        tailR[i] = (float)(envelope * (voiceA * 0.75 + voiceB * 0.12));
                    }
                    float loudness = (float)(gain * (noteIndex == 0 ? 0.85 : 1.0));
                    Add(left, start, tailL, loudness);
                    Add(right, start, tailR, loudness);
                }
            }
        }

        // Bass: the chord root two octaves down, on the one and halfway through the bar.
        for (int bar = 0; bar < Bars; bar++)
        {
            foreach (var (beat, length, gain) in new[] { (0.0, 1.7, 0.9), (2.5, 1.1, 0.6) })
            {
                double hz = Hertz(Chords[bar][0] - 12);
                int start = (int)Math.Round(((bar * 4 + beat) * Beat) * Rate);
                int lengthSamples = (int)(length * Beat * Rate);
                var tail = new float[lengthSamples];
                for (int i = 0; i < lengthSamples; i++)
                {
                    double t = (double)i / Rate;
                    double phase = 2 * Math.PI * hz * t;
                    double envelope = Math.Min(1, i / (Rate * 0.010)) * Math.Exp(-t / 0.42);
                    tail[i] = (float)(envelope * (Math.Sin(phase) + 0.22 * Math.Sin(2 * phase)) * gain * 0.95);
                }
                Add(mix, start, tail, 1);
            }
        }

        // Melody: a soft sine with a little vibrato.
        foreach (var (bar, beat, note, length) in Melody)
        {
            double hz = Hertz(note);
            int start = (int)Math.Round(((bar * 4 + beat) * Beat) * Rate);
            int lengthSamples = (int)(length * Beat * Rate + 0.5 * Rate);
            var tail = new float[lengthSamples];
            for (int i = 0; i < lengthSamples; i++)
            {
                double t = (double)i / Rate;
                double vibrato = 1 + 0.0025 * Math.Sin(2 * Math.PI * 5.2 * t) * Math.Min(1, t / 0.25);
                double phase = 2 * Math.PI * hz * vibrato * t;
                double attack = Math.Min(1, t / 0.018);
                double release = Math.Min(1, (length * Beat + 0.5 - t) / 0.25);
                double envelope = attack * Math.Max(0, release) * Math.Exp(-t / 1.1);
                tail[i] = (float)(envelope * (Math.Sin(phase) + 0.10 * Math.Sin(2 * phase)) * 0.85);
            }
            Add(mix, start, tail, 1);
        }

        // Drums.
        double OnePole(float[] tail, double coefficient, double initial = 0, bool highPass = false)
        {
            double state = initial, previous = 0;
            for (int i = 0; i < tail.Length; i++)
            {
                double input = tail[i];
                state += coefficient * (input - state);
                tail[i] = (float)(highPass ? input - state : state);
                previous = input;
            }
            return state;
        }

        for (int bar = 0; bar < Bars; bar++)
        {
            // Kick on the one and the three, with a ghost note in the odd bars.
            foreach (double beat in bar % 2 == 1 ? new[] { 0.0, 2.0, 3.5 } : new[] { 0.0, 2.0 })
            {
                double gain = beat == 3.5 ? 0.45 : 1.0;
                int start = (int)Math.Round(((bar * 4 + beat) * Beat) * Rate);
                int lengthSamples = (int)(0.22 * Rate);
                var tail = new float[lengthSamples];
                for (int i = 0; i < lengthSamples; i++)
                {
                    double t = (double)i / Rate;
                    double hz = 62 + 78 * Math.Exp(-t / 0.035);
                    double phase = 2 * Math.PI * hz * t;
                    tail[i] = (float)(Math.Sin(phase) * Math.Exp(-t / 0.085) * gain);
                }
                Add(mix, start, tail, 1);
            }

            // Brushed snare on two and four: filtered noise plus a touch of tone.
            foreach (double beat in new[] { 1.0, 3.0 })
            {
                int start = (int)Math.Round(((bar * 4 + beat) * Beat) * Rate);
                int lengthSamples = (int)(0.16 * Rate);
                var tail = new float[lengthSamples];
                for (int i = 0; i < lengthSamples; i++)
                {
                    double t = (double)i / Rate;
                    tail[i] = (float)(rng.NextDouble() * 2 - 1) * (float)Math.Exp(-t / 0.045);
                }
                OnePole(tail, 0.12);                                       // warm it up
                OnePole(tail, 0.02, 0, highPass: true);                      // take out the rumble
                for (int i = 0; i < lengthSamples; i++)
                    tail[i] = (tail[i] * 0.9f + (float)(Math.Sin(2 * Math.PI * 185 * (double)i / Rate) * Math.Exp(-(double)i / Rate / 0.03) * 0.25)) * (float)Math.Min(1, i / (Rate * 0.003));
                Add(mix, start, tail, 1);
            }

            // Eighths on the hats, swung, louder on the beats.
            for (int eighth = 0; eighth < 8; eighth++)
            {
                double gain = eighth % 2 == 0 ? (eighth % 4 == 0 ? 0.9 : 0.55) : 0.32;
                int start = (int)Math.Round(((bar * 4 + Swung(eighth * 0.5)) * Beat) * Rate);
                int lengthSamples = (int)(0.07 * Rate);
                var tail = new float[lengthSamples];
                for (int i = 0; i < lengthSamples; i++)
                {
                    double t = (double)i / Rate;
                    tail[i] = (float)(rng.NextDouble() * 2 - 1) * (float)Math.Exp(-t / 0.016);
                }
                OnePole(tail, 0.04, 0, highPass: true);
                for (int i = 0; i < lengthSamples; i++) tail[i] *= (float)Math.Min(1, i / (Rate * 0.002)); // no click on the attack
                Add(mix, start, tail, gain * 2.0);
            }
        }

        // A whisper of vinyl: a faint noise bed and the occasional tick.
        for (int i = 0; i < frames; i++)
        {
            mix[i] += (float)((rng.NextDouble() * 2 - 1) * 0.007);
            if (rng.NextDouble() < 1.2 / Rate) mix[i] += (float)((rng.NextDouble() * 2 - 1) * 0.05);
        }

        // Master: fold the mono mix under a one-pole low-pass for warmth, saturate gently, balance, normalise.
        double state = 0, rumble = 0;
        float peak = 0;
        var output = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            double mono = mix[i] * 0.20;
            rumble += 0.006 * (mono - rumble);
            mono -= rumble; // below ~30 Hz there is only headroom to lose
            state += 0.16 * (mono - state);
            double warm = state + (mono - state) * 0.5; // keep the hats audible
            double l = Math.Tanh((left[i] * 0.085 + warm) * 1.6);
            double r = Math.Tanh((right[i] * 0.085 + warm * 0.985) * 1.6);
            output[2 * i] = (float)l;
            output[2 * i + 1] = (float)r;
            peak = Math.Max(peak, Math.Max(Math.Abs((float)l), Math.Abs((float)r)));
        }
        double normalise = peak > 0 ? 0.82 / peak : 1;
        var bytes = new byte[output.Length * 2];
        for (int i = 0; i < output.Length; i++)
        {
            short sample = (short)(Math.Clamp(output[i] * normalise, -1.0, 1.0) * short.MaxValue);
            bytes[2 * i] = (byte)(sample & 0xFF);
            bytes[2 * i + 1] = (byte)((sample >> 8) & 0xFF);
        }
        return bytes;
    }
}
