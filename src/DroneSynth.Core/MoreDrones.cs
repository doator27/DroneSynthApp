namespace DroneSynth.Core;

/// <summary>What can be set on every drone after the second. Names are used in preset files.</summary>
public enum DroneControl { Tuning, Pitch, Ratio, Shape, Wave, SubMix, SubOctave, Cutoff, Resonance, Filter, Volume, Pan, LfoRatio, LfoWave, ToneDepth, ToneTarget, CutoffDepth, VolumeDepth, LfoTiming, LfoRate, LfoShape }

public sealed record DroneControlInfo(DroneControl Id, string Name, float Default, string[]? Options, Func<float, string> Format, string Help, bool Bipolar = false)
{
    public float Clamp(float v) => !float.IsFinite(v) ? Default : Options is null ? Math.Clamp(v, 0f, 1f) : Math.Clamp(MathF.Round(v), 0f, Options.Length - 1);
}

/// <summary>A drone after the first two: as many as you like, each tuned freely or at a ratio of drone I, with an LFO at a ratio of LFO I.</summary>
public sealed class MoreDrone
{
    /// <summary>All drones together, the first two included.</summary>
    public const int MostDrones = 256;
    public const int Most = MostDrones - 2;
    public const float RatioMin = 1f / 64f, RatioMax = 64f;

    public static float Ratio(float knob) => Params.Exp(knob, RatioMin, RatioMax);
    public static float RatioKnob(float ratio) => Params.ExpInverse(Math.Clamp(ratio, RatioMin, RatioMax), RatioMin, RatioMax);

    private static string Percent(float v) => $"{v * 100:0}%";
    private static string Signed(float v) => $"{(v - 0.5f) * 200:+0;-0;0}";
    private static string RatioText(float v) => $"{Ratio(v):0.###}×";
    public static readonly DroneControlInfo[] Controls =
    [
        new(DroneControl.Tuning, "Tuned", 1, ["Freely", "To drone I"], v => v > 0 ? "To drone I" : "Freely", "Freely has a pitch of its own. To drone I follows drone I at a ratio, such as 3/2 for a fifth"),
        new(DroneControl.Pitch, "Pitch", Params.ExpInverse(110f, Params.PitchMin, Params.PitchMax), null, v => $"{Params.PitchHz(v):0.0} Hz", "Pitch, 27 Hz to 1.6 kHz"),
        new(DroneControl.Ratio, "Ratio", RatioKnob(2f), null, RatioText, "How many times as high as drone I, 1/64 to 64"),
        new(DroneControl.Shape, "Shape", 0.5f, null, v => v < 0.02f ? "Square" : v > 0.98f ? "Saw" : MathF.Abs(v - 0.5f) < 0.01f ? "Triangle" : Percent(v), "Square through triangle to saw. With another wave: how much of it there is"),
        new(DroneControl.Wave, "Wave", 0, Waves.Names, v => Waves.Names[(int)v], "The wave it plays"),
        new(DroneControl.SubMix, "Sub mix", 0f, null, Percent, "How much of the lower octave is mixed in"),
        new(DroneControl.SubOctave, "Sub octave", 0, ["-1", "-2"], v => v > 0 ? "-2" : "-1", "How far below the lower octave is"),
        new(DroneControl.Cutoff, "Cutoff", 0.7f, null, v => Params.CutoffHz(v) is var hz && hz < 1000 ? $"{hz:0} Hz" : $"{Params.CutoffHz(v) / 1000:0.00} kHz", "Filter frequency"),
        new(DroneControl.Resonance, "Resonance", 0.1f, null, Percent, "Emphasis at the cutoff. Near the top the filter sings by itself"),
        new(DroneControl.Filter, "Lets through", 0, ["Lows", "Highs"], v => v > 0 ? "Highs" : "Lows", "Which side of the cutoff is heard"),
        new(DroneControl.Volume, "Volume", 0.6f, null, Percent, "Level. The top fifth drives it into distortion"),
        new(DroneControl.Pan, "Pan", 0.5f, null, v => MathF.Abs(v - 0.5f) < 0.005f ? "Centre" : $"{(v < 0.5f ? "L" : "R")}{MathF.Abs(v - 0.5f) * 200:0}", "Place between left and right", true),
        new(DroneControl.LfoRatio, "LFO speed", RatioKnob(1f), null, RatioText, "How many times as fast as LFO I its own LFO runs, 1/64 to 64"),
        new(DroneControl.LfoWave, "LFO wave", 1, Params.Get(ParamId.LfoWave1).Options!, v => Params.Get(ParamId.LfoWave1).Options![(int)v], "The shape of its own LFO"),
        new(DroneControl.ToneDepth, "LFO to tone", 0.5f, null, Signed, "How much its LFO moves the pitch or shape", true),
        new(DroneControl.ToneTarget, "LFO moves", 1, ["Pitch", "Shape"], v => v > 0 ? "Shape" : "Pitch", "What LFO to tone moves"),
        new(DroneControl.CutoffDepth, "LFO to filter", 0.5f, null, Signed, "How much its LFO moves the filter", true),
        new(DroneControl.VolumeDepth, "LFO to volume", 0f, null, Percent, "How much its LFO turns the volume up and down"),
        new(DroneControl.LfoTiming, "LFO timing", 0, ["Ratio", "Free"], v => v > 0 ? "Free" : "Ratio", "Ratio keeps its LFO in step with LFO I. Free gives it a speed of its own"),
        new(DroneControl.LfoRate, "LFO speed", Params.Get(ParamId.LfoRate).Default, null, v => $"{Params.Hz(Params.RateHz(v))} Hz", $"Speed of its own LFO, {Params.RateMin} to {Params.RateMax} Hz"),
        new(DroneControl.LfoShape, "LFO shape", 0, Waves.Names, v => Waves.Names[(int)v], "Any wave for its LFO, drawn ones too, in place of the LFO wave"),
    ];
    public static DroneControlInfo Info(DroneControl c) => Controls[(int)c];

    internal float[] Values { get; private init; } = [.. Controls.Select(c => c.Default)];
    public float this[DroneControl c]
    {
        get => Values[(int)c];
        set => Values[(int)c] = Info(c).Clamp(value);
    }
    public MoreDrone Clone() => new() { Values = (float[])Values.Clone() };

    internal Dictionary<string, float> ToDto() => Controls.ToDictionary(c => c.Id.ToString(), c => this[c.Id]);
    internal static MoreDrone FromDto(Dictionary<string, float>? dto)
    {
        var d = new MoreDrone();
        foreach (var (key, value) in dto ?? [])
            if (Enum.TryParse<DroneControl>(key, out var c) && Enum.IsDefined(c)) d[c] = value;
        return d;
    }

    /// <summary>Part way between two sets of drones. Those only in one of them fade.</summary>
    internal static List<MoreDrone> Blend(List<MoreDrone> a, List<MoreDrone> b, float s, bool second)
    {
        var list = new List<MoreDrone>();
        for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
        {
            var (from, to) = (i < a.Count ? a[i] : null, i < b.Count ? b[i] : null);
            var d = ((second ? to : from) ?? from ?? to)!.Clone();
            if (from is not null && to is not null)
            {
                foreach (var c in Controls) if (c.Options is null) d[c.Id] = from[c.Id] + (to[c.Id] - from[c.Id]) * s;
            }
            else d[DroneControl.Volume] *= from is null ? s : 1f - s;
            list.Add(d);
        }
        return list;
    }
}

/// <summary>Ways to tune and spread the drones after the second.</summary>
public sealed record DroneLayout(string Name, string About)
{
    public static readonly DroneLayout[] All =
    [
        new("Harmonics", "2, 3, 4, 5 times drone I and on: they melt into one huge tone"),
        new("Octaves and fifths", "Open and calm, however many there are"),
        new("Close together", "All around drone I, a hair apart: slow beating, like a choir"),
        new("In the key", "Up the notes of your key, or a minor scale when there is none"),
        new("Just chord", "A pure major chord over several octaves"),
        new("Golden ratio", "Never lines up: bells and metal, and no standing wave"),
        new("Random", "Simple ratios, and everything else by chance"),
    ];

    private static readonly float[] Open = [1.5f, 2f, 3f, 0.5f, 4f, 6f, 1f, 0.75f, 8f, 12f];
    private static readonly float[] Chord = [1.25f, 1.5f, 2f, 2.5f, 3f, 4f, 0.5f, 5f, 6f, 8f];
    private static readonly float[] Simple = [0.5f, 0.75f, 1f, 1.25f, 4f / 3f, 1.5f, 5f / 3f, 2f, 2.5f, 3f, 4f, 5f, 6f, 8f];

    /// <summary>Retunes the drones from one place in the list on, so ones added later fit in with those before.</summary>
    public static void Apply(int layout, Patch p, int from, Random random)
    {
        float[] notes = layout == 3 ? KeyNotes(p) : [];
        for (int i = from; i < p.More.Count; i++)
        {
            var d = p.More[i];
            void Ratio(float r) { d[DroneControl.Tuning] = 1; d[DroneControl.Ratio] = MoreDrone.RatioKnob(r); }
            float step = i / 2 + 1, side = i % 2 == 0 ? -1f : 1f, height;
            switch (layout)
            {
                case 0: Ratio(i % 62 + 2); height = i % 62 + 2; break;
                case 1: Ratio(height = Open[i % Open.Length]); break;
                case 2: Ratio(height = 1f + side * 0.0012f * step); break;
                case 3:
                    d[DroneControl.Tuning] = 0;
                    d[DroneControl.Pitch] = notes[i % notes.Length];
                    height = MathF.Max(1f, Params.PitchHz(notes[i % notes.Length]) / Params.PitchHz(p[ParamId.Pitch1]));
                    break;
                case 4: Ratio(height = Chord[i % Chord.Length]); break;
                case 5:
                    double octaves = (i + 1) * Math.Log2((1 + Math.Sqrt(5)) / 2) % 4 - 1; // folded into four octaves
                    Ratio(height = (float)Math.Pow(2, octaves));
                    break;
                default:
                    Ratio(height = Simple[random.Next(Simple.Length)]);
                    d[DroneControl.Shape] = random.NextSingle();
                    d[DroneControl.Cutoff] = 0.4f + 0.45f * random.NextSingle();
                    d[DroneControl.Resonance] = 0.7f * random.NextSingle();
                    d[DroneControl.LfoWave] = random.Next(1, MoreDrone.Info(DroneControl.LfoWave).Options!.Length);
                    d[DroneControl.ToneDepth] = 0.35f + 0.3f * random.NextSingle();
                    d[DroneControl.ToneTarget] = 1;
                    break;
            }
            // High ones are quieter, as in nature; each breathes at its own speed, spread from left to right.
            d[DroneControl.Volume] = Math.Clamp(0.66f * MathF.Pow(MathF.Max(1f, height), -0.22f), 0.2f, 0.66f);
            d[DroneControl.Pan] = 0.5f + side * Math.Min(0.4f, 0.08f * step);
            d[DroneControl.LfoRatio] = MoreDrone.RatioKnob(layout == 6 ? Simple[random.Next(Simple.Length)] : 0.5f + i % 12 * 0.25f);
            d[DroneControl.LfoTiming] = 0;
            if (!p.Plain) d[DroneControl.VolumeDepth] = 0.35f;
        }
    }

    /// <summary>A drone for a sound built up from one tone: drone I's wave with the filter open, holding still.</summary>
    public static MoreDrone Plain(Patch p)
    {
        var d = new MoreDrone();
        d[DroneControl.Wave] = p[ParamId.WaveShape1];
        d[DroneControl.Shape] = p[ParamId.XWave1];
        d[DroneControl.SubMix] = 0;
        d[DroneControl.Cutoff] = 1;
        d[DroneControl.Resonance] = 0;
        d[DroneControl.ToneDepth] = d[DroneControl.CutoffDepth] = 0.5f;
        d[DroneControl.VolumeDepth] = 0;
        return d;
    }

    /// <summary>The notes of the key from drone I up, for about three octaves, as pitch knob positions.</summary>
    private static float[] KeyNotes(Patch p)
    {
        int scale = Scales.Active(p.Values) is > 0 and var s ? s : 3, root = (int)p[ParamId.ScaleRoot];
        float from = MathF.Log2(Params.PitchHz(p[ParamId.Pitch1]));
        var notes = new List<float>();
        float last = Scales.Snap(from, scale, root);
        for (int k = 1; k <= 38; k++)
        {
            float note = Scales.Snap(from + k / 12f, scale, root), knob = Params.ExpInverse(MathF.Pow(2f, note), Params.PitchMin, Params.PitchMax);
            if (note > last + 0.01f && knob <= 1f) { notes.Add(knob); last = note; }
        }
        if (notes.Count == 0) notes.Add(p[ParamId.Pitch1]);
        return [.. notes];
    }
}
