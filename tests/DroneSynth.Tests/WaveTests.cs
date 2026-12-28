using DroneSynth.Core;

namespace DroneSynth.Tests;

public sealed class WaveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "waves-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    /// <summary>One drone or line alone, filter open, nothing added.</summary>
    private static Patch Alone(int part, int option)
    {
        var p = new Patch();
        p[ParamId.Volume1] = part == 0 ? 0.6f : 0; p[ParamId.Volume2] = part == 1 ? 0.6f : 0;
        p[ParamId.OscMix1] = p[ParamId.OscMix2] = 0; p[ParamId.Cutoff1] = p[ParamId.Cutoff2] = 1; p[ParamId.Reso1] = p[ParamId.Reso2] = 0;
        p[ParamId.OscDepth1] = p[ParamId.OscDepth2] = p[ParamId.CutDepth1] = p[ParamId.CutDepth2] = 0.5f;
        p[ParamId.Analog] = 0; p[ParamId.DelayMix] = p[ParamId.ReverbMix] = 0; p[ParamId.PitchLink] = p[ParamId.HardSync] = 0;
        p[ParamId.Pitch1] = p[ParamId.Pitch2] = Params.ExpInverse(110, Params.PitchMin, Params.PitchMax);
        p[ParamId.XWave1] = p[ParamId.XWave2] = 1;
        for (int l = 0; l < Groove.LineCount; l++)
        {
            int o = l * Params.LineStride;
            p[ParamId.LineWave1 + o] = 1; p[ParamId.LineEcho1 + o] = p[ParamId.LineReverb1 + o] = 0; p[ParamId.LineChord1 + o] = 0; p[ParamId.LineCutoff1 + o] = 1;
        }
        p[ParamId.WaveShape1 + part] = option;
        if (part is >= Waves.FirstLine and < Waves.FirstLfo) { p.Groove[0].Line(part - Waves.FirstLine, "45:64 - - - - - - -"); p[ParamId.Play] = 1; }
        return p;
    }

    private static float[] Hear(Patch p, float seconds = 0.6f)
    {
        var e = new SynthEngine(1);
        e.Load(p);
        var all = new List<float>();
        var b = new float[960];
        for (int i = 0; i < seconds * 100; i++) { e.Process(b); for (int k = 0; k < b.Length; k += 2) all.Add(b[k]); }
        return [.. all.Skip(9600)];
    }

    private static double Tone(float[] x, double hz)
    {
        double re = 0, im = 0;
        for (int i = 0; i < x.Length; i++) { double w = 0.5 - 0.5 * Math.Cos(Math.Tau * i / x.Length), a = Math.Tau * hz * i / 48000; re += w * x[i] * Math.Cos(a); im += w * x[i] * Math.Sin(a); }
        return Math.Sqrt(re * re + im * im) / x.Length * 4;
    }

    [Fact]
    public void ADrawingSoundsTheSameOnEveryDroneAndLine()
    {
        // Only the third overtone and a little of the first: nothing the instruments make themselves.
        var drawing = Waves.Sample(p => 0.25f * MathF.Sin(MathF.Tau * p) + 0.7f * MathF.Sin(MathF.Tau * 3 * p));
        for (int part = 0; part < Waves.FirstLfo; part++)
        {
            var p = Alone(part, Waves.FirstMine + 2);
            p.Waves[2] = drawing;
            var x = Hear(p);
            double one = Tone(x, 110), two = Tone(x, 220), three = Tone(x, 330);
            Assert.True(three > 0.01 && three / one is > 1.8 and < 4 && two < three * 0.1, $"{Waves.Parts[part]}: {one:0.0000} {two:0.0000} {three:0.0000}");
        }
    }

    [Fact]
    public void EveryShapeWorksEverywhereAndIsAboutAsLoud()
    {
        Parallel.For(0, 5 * Waves.Names.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, k =>
        {
            var x = Hear(Alone(k / Waves.Names.Length, k % Waves.Names.Length), 0.45f);
            Assert.All(x, v => Assert.True(float.IsFinite(v)));
            Assert.InRange(MathF.Sqrt(x.Average(v => v * v)), 0.01f, 0.5f);
        });
    }

    [Fact]
    public void HighNotesDontAlias()
    {
        var p = Alone(0, 5); // the sharp-edged saw
        p[ParamId.Pitch1] = Params.ExpInverse(1900, Params.PitchMin, Params.PitchMax);
        double hz = Params.PitchHz(p[ParamId.Pitch1]);
        var x = Hear(p, 0.8f);
        double tone = Tone(x, hz);
        // Halfway between the overtones there should be next to nothing.
        for (int n = 1; n < 8; n++) Assert.True(Tone(x, hz * (n + 0.5)) < tone * 0.004, $"{n}: {Tone(x, hz * (n + 0.5)) / tone}");
    }

    [Fact]
    public void ChangingTheWaveDoesntClick()
    {
        var p = Alone(0, 1);
        var e = new SynthEngine(1);
        e.Load(p);
        var b = new float[960];
        for (int i = 0; i < 60; i++) e.Process(b);
        float before = Step(b), most = 0;
        foreach (int option in new[] { 2, 15, 1 })
        {
            e.SetParam(ParamId.WaveShape1, option);
            for (int i = 0; i < 12; i++) { e.Process(b); most = Math.Max(most, Step(b)); }
        }
        Assert.True(most < before * 12, $"{before} {most}");
        static float Step(float[] x) { float m = 0; for (int i = 2; i < x.Length; i += 2) m = Math.Max(m, Math.Abs(x[i] - x[i - 2])); return m; }
    }

    [Fact]
    public void BothLfosFollowAnyShape()
    {
        var p = new Patch();
        p.Waves[0] = Waves.Sample(x => x < 0.3f ? -0.4f : 0.9f);
        p[ParamId.WaveShape6] = p[ParamId.WaveShape7] = Waves.FirstMine;
        p[ParamId.LfoRate] = Params.ExpInverse(5, Params.RateMin, Params.RateMax);
        var e = new SynthEngine(1);
        e.Load(p);
        var b = new float[64];
        var seen = new HashSet<float>();
        for (int i = 0; i < 1000; i++) { e.Process(b); seen.Add(MathF.Round(e.Lfo1, 2)); Assert.Equal(e.Lfo1, e.Lfo2, 0.05f); }
        Assert.Contains(-0.4f, seen); Assert.Contains(0.9f, seen);
    }

    [Fact]
    public void DrawingsAreKeptInPresetsAndStayWhenOthersLoad()
    {
        using var app = new Controller(new SynthEngine(2), new PresetStore(_dir));
        float knob = app.Get(ParamId.XWave1);
        Assert.True(app.EditWave(0, s => Waves.Draw(s, 0.2f, 0.9f, 0.6f, -0.5f)));
        Assert.Equal(Waves.FirstMine, app.WaveOf(0));
        app.ChooseWave(3, Waves.FirstMine); // the lead can have it too
        var drawn = app.Patch.Waves[0]!;
        Assert.Equal(0.2f, drawn[(int)(0.4f * Waves.Points)], 0.02f);

        var back = Patch.FromJson(app.Patch.ToJson());
        Assert.Equal(Waves.FirstMine, back[ParamId.WaveShape4]);
        Assert.All(drawn.Zip(back.Waves[0]!), q => Assert.Equal(q.First, q.Second, 0.001f));
        Assert.Null(back.Waves[1]);
        Assert.Null(Patch.FromJson("""{"Waves":["nonsense"]}""").Waves[0]);

        app.ChooseWave(0, 0);
        Assert.Equal(knob, app.Get(ParamId.XWave1)); // its own wave is as it was
        app.Load(PresetStore.Factory[2]);
        Assert.Same(drawn, app.Patch.Waves[0]);
        app.Undo(); app.Undo(); app.Undo(); app.Undo();
        Assert.Null(app.Patch.Waves[0]);
    }

    [Fact]
    public void AllEightPlacesCanBeFilled()
    {
        using var app = new Controller(new SynthEngine(2), new PresetStore(_dir));
        for (int i = 0; i < Waves.Mine; i++) { app.ChooseWave(0, 1); Assert.True(app.EditWave(0, Waves.Double)); }
        app.ChooseWave(0, 1);
        Assert.False(app.EditWave(0, Waves.Flip));
        app.ChooseWave(0, Waves.FirstMine + 3);
        Assert.True(app.EditWave(0, Waves.Flip));
    }
}
