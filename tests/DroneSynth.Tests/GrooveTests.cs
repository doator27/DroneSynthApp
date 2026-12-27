using DroneSynth.Core;
using DroneSynth.UI;
using Xunit;

namespace DroneSynth.Tests;

public sealed class GrooveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-groove-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    /// <summary>Groove only: the drones and all reverb are down.</summary>
    private static Patch Quiet(int bpm = 150)
    {
        var p = new Patch();
        p[ParamId.Volume1] = p[ParamId.Volume2] = p[ParamId.DelayMix] = p[ParamId.ReverbMix] = p[ParamId.DrumReverb] = 0;
        for (int l = 0; l < 3; l++) p[ParamId.LineEcho1 + l * Params.LineStride] = p[ParamId.LineReverb1 + l * Params.LineStride] = 0;
        p[ParamId.PhonesVolume] = 1; p[ParamId.Analog] = 0; p[ParamId.Play] = 1; p[ParamId.Tempo] = bpm - 40;
        return p;
    }

    /// <summary>Left channel.</summary>
    private static float[] Render(Patch p, float seconds, SynthEngine? e = null)
    {
        if (e is null)
        {
            // Let the start-up fade and control smoothing finish before the groove starts.
            e = new SynthEngine();
            var stopped = p.Clone();
            stopped[ParamId.Play] = 0;
            e.Load(stopped);
            for (int i = 0; i < 50; i++) e.Process(new float[960]);
        }
        e.Load(p);
        var b = new float[(int)(seconds * SynthEngine.SampleRate) * 2];
        for (int i = 0; i < b.Length; i += 960) e.Process(b.AsSpan(i, Math.Min(960, b.Length - i)));
        return b.Where((_, i) => i % 2 == 0).ToArray();
    }

    private static float Peak(IEnumerable<float> x) => x.Max(MathF.Abs);

    /// <summary>Times in seconds where sound starts after near silence.</summary>
    private static List<float> Onsets(float[] x)
    {
        var found = new List<float>();
        int quiet = 480;
        for (int i = 0; i < x.Length; i++)
        {
            if (MathF.Abs(x[i]) < 0.003f) { quiet++; continue; }
            if (quiet >= 480) found.Add(i / (float)SynthEngine.SampleRate);
            quiet = 0;
        }
        return found;
    }

    [Fact]
    public void StepsLandOnTheTempoAndSwingMovesOddOnes()
    {
        var p = Quiet(); // 150 BPM: a sixteenth is 0.1 s
        p.Groove[0].Drum(6, "xx..");
        p[ParamId.DrumDecay1 + 6] = 0;
        float first = Onsets(Render(p, 1)) is var a ? a[0] : 0;
        Assert.Equal([0f, 0.1f, 0.4f, 0.5f, 0.8f, 0.9f], a.Select(t => MathF.Round(t - first, 2)));
        Assert.InRange(first, 0, 0.005f);
        p[ParamId.Swing] = 0.5f;
        var s = Onsets(Render(p, 1));
        Assert.InRange(s[1] - s[0], 0.127f, 0.133f);
        Assert.InRange(s[2] - s[0], 0.398f, 0.402f);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void EveryDrumSoundsStopsAndCanBeSilenced(int drum)
    {
        var p = Quiet(60);
        p.Groove[0].Drum(drum, "X...............");
        var x = Render(p, 3.9f);
        Assert.InRange(Peak(x[..24000]), 0.05f, 1f);
        Assert.True(Peak(x[^4800..]) < 0.005f, "still ringing");
        p.Groove[0].Drum(drum, "x...............");
        Assert.True(Peak(Render(p, 0.5f)) < Peak(x[..24000]), "accent isn't louder");
        p[ParamId.DrumOn1 + drum] = 1;
        Assert.True(Peak(Render(p, 0.5f)) < 0.001f);
    }

    [Theory]
    [InlineData(0, 45, 110)]
    [InlineData(1, 69, 440)]
    [InlineData(2, 57, 220)]
    public void LinesPlayTheRightNote(int line, int midi, float hz)
    {
        var p = Quiet(60);
        int o = line * Params.LineStride;
        p.Groove[0].Line(line, $"{midi} - - - - - - - - - - - - - - -");
        p[ParamId.LineWave1 + o] = 0.5f; p[ParamId.LineChord1 + o] = 0; p[ParamId.LineDecay1 + o] = 1; p[ParamId.LineCutoff1 + o] = 0.9f; p[ParamId.LineReso1 + o] = 0;
        var x = Render(p, 1.5f)[24000..];
        int crossings = Enumerable.Range(1, x.Length - 1).Count(i => x[i - 1] < 0 && x[i] >= 0);
        Assert.InRange(crossings, hz - 1.5f, hz + 1.5f);
    }

    private static float[] Held(string notes, int bpm, float seconds, Action<Patch>? change = null)
    {
        var p = Quiet(bpm);
        p.Groove[0].Line(1, notes);
        p[ParamId.LineWave2] = 0.5f; p[ParamId.LineChord2] = 0; p[ParamId.LineDecay2] = 0.3f; p[ParamId.LineCutoff2] = 0.9f; p[ParamId.LineReso2] = 0; p[ParamId.LineAttack2] = 0;
        change?.Invoke(p);
        return Render(p, seconds);
    }

    [Fact]
    public void LongNotesHoldTheirLevelThenEnd()
    {
        // At 60 bpm a 64th is 1/16 s, or 3000 samples.
        var x = Held("69:32 - - - - - - - - - - - - - - -", 60, 3);
        float early = Peak(x[60000..62000]), late = Peak(x[92000..94000]);
        Assert.InRange(late, early * 0.97f, early * 1.03f);
        Assert.True(early > 0.02f && Peak(x[110000..]) < early * 0.01f);
        Assert.True(Peak(Held("69 - - - - - - - - - - - - - - -", 60, 3)[92000..94000]) < early * 0.05f); // without a length it fades
        // A slow attack ends on time as well, and a whole bar runs into the next.
        Assert.True(Peak(Held("69:4 - - - - - - - - - - - - - - -", 60, 2, p => p[ParamId.LineAttack2] = 1)[40000..]) < 0.001f);
        Assert.True(Peak(Held("69:64 - - - - - - - - - - - - - - -", 60, 5)[185000..191000]) > early * 0.9f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1f)]
    public void SixtyFourthsStartOnTimeAndSwingWithTheirSixteenth(float swing)
    {
        // Notes on the 1st, 2nd and 4th 64ths of step 1, and the 3rd of step 2.
        var x = Held("69:1/69:1/-/69:1 -/-/69:1 - - - - - - - - - - - - - -", 60, 0.6f, p => p[ParamId.Swing] = swing);
        float shift = swing * 0.6f, first = (1 + shift) * 3000, second = (1 - shift) * 3000, step2 = (1 + shift) * 12000;
        // Each one is louder just after it starts than just before.
        foreach (float at in new[] { first, 3 * first, step2 + 2 * second })
            Assert.True(Peak(x[(int)(at + 100)..(int)(at + 700)]) > 1.15f * Peak(x[(int)(at - 400)..(int)at]), $"nothing starts at {at}");
    }

    [Fact]
    public void StoppingEndsAHeldNote()
    {
        var p = Quiet(60);
        p.Groove[0].Line(1, "69:64 - - - - - - - - - - - - - - -");
        var e = new SynthEngine();
        Assert.True(Peak(Render(p, 1, e)[40000..]) > 0.01f);
        p[ParamId.Play] = 0;
        Render(p, 0.5f, e);
        Assert.True(Peak(Render(p, 0.5f, e)) < 0.001f);
    }

    [Fact]
    public void LoopPlaysPatternsInTurnAndPatternChangesWaitForTheBar()
    {
        var p = Quiet(200); // a bar is 1.2 s
        p[ParamId.Chain] = 2;
        var e = new SynthEngine();
        var seen = new List<int>();
        for (int i = 0; i < 4; i++) { Render(p, i == 0 ? 0.6f : 1.2f, e); seen.Add(e.Groove.PlayingPattern); }
        Assert.Equal([0, 1, 2, 0], seen);
        p[ParamId.Chain] = 0; p[ParamId.Pattern] = 3;
        Render(p, 0.3f, e);
        Assert.Equal(0, e.Groove.PlayingPattern);
        Render(p, 0.6f, e);
        Assert.Equal(3, e.Groove.PlayingPattern);
    }

    [Fact]
    public void PumpDucksTheDronesEvenWithTheKickSilenced()
    {
        var p = Quiet(60);
        p[ParamId.Volume1] = 0.6f; p[ParamId.DrumOn1] = 1; p[ParamId.Pump] = 1;
        p.Groove[0].Drum(0, "........x.......");
        var x = Render(p, 2.9f);
        float before = Peak(x[80000..95000]), hit = Peak(x[96100..97500]), after = Peak(x[^4800..]);
        Assert.True(hit < before * 0.35f, $"{hit} against {before}");
        Assert.True(after > before * 0.9f);
    }

    [Fact]
    public void DroneSequencerFollowsTheBeat()
    {
        var p = Quiet(120); // a beat is 0.5 s
        p[ParamId.SeqOn] = 1; p[ParamId.DroneSync] = 1; p[ParamId.SeqRate] = 1;
        var e = new SynthEngine();
        var seen = new List<int>();
        for (int i = 0; i < 5; i++) { Render(p, i == 0 ? 0.25f : 0.5f, e); seen.Add(e.CurrentStep); }
        Assert.Equal([0, 1, 2, 3, 0], seen);
    }

    [Fact]
    public void GrooveJacksReachTheDrones()
    {
        static float Hz(bool patched)
        {
            var p = Quiet(60);
            p[ParamId.Volume1] = 0.6f; p[ParamId.LineLevel1] = 0; p[ParamId.OscMix1] = 0; p[ParamId.XWave1] = 0.5f; p[ParamId.Cutoff1] = 1;
            p[ParamId.Pitch1] = Params.ExpInverse(200, 27, 1600);
            p.Groove[0].Line(0, "48 - - - - - - - - - - - - - - -"); // an octave over C2: 1 V
            if (patched) p.Connect(Jack.BassOut, Jack.Pitch1In);
            var x = Render(p, 1.5f)[24000..];
            return Enumerable.Range(1, x.Length - 1).Count(i => x[i - 1] < 0 && x[i] >= 0);
        }
        Assert.InRange(Hz(false), 197, 203);
        Assert.InRange(Hz(true), 396, 404);
    }

    [Fact]
    public void StoppedGrooveIsSilentAndTheDronesDoNotChange()
    {
        var p = Quiet();
        p.Groove[0].Drum(0, "X").Line(0, "36");
        p[ParamId.Play] = 0;
        Assert.True(Peak(Render(p, 0.5f)) < 0.001f);
    }

    [Fact]
    public void FullMixStaysCleanInEveryGroovePreset()
    {
        Parallel.ForEach(PresetStore.Factory.Where(f => f[ParamId.Play] == 1), f =>
        {
            var x = Render(f, 5);
            Assert.All(x, v => Assert.True(float.IsFinite(v)));
            Assert.InRange(Peak(x), 0.1f, 0.99f);
        });
        Assert.Equal(4, PresetStore.Factory.Count(f => f[ParamId.Play] == 1));
    }

    [Fact]
    public void PatternsSurviveSavingAndOldOrDamagedFilesLoad()
    {
        var p = new Patch();
        p.Groove[2].Drum(4, "x.X?").Line(1, "60! - 62~ 64!~ 50:12 -/61:1/-/63!:64");
        var q = Patch.FromJson(p.ToJson());
        for (int i = 0; i < 4; i++) { Assert.Equal(p.Groove[i].Drums, q.Groove[i].Drums); Assert.Equal(p.Groove[i].Ticks, q.Groove[i].Ticks); }
        Assert.Equal(Hit.Maybe, q.Groove[2].Drums[4, 3]);
        Assert.Equal(new NoteStep(64, true, true), q.Groove[2].Notes[1, 3]);
        Assert.Equal(new NoteStep(50, Length: 12), q.Groove[2].Notes[1, 4]);
        Assert.Equal(new NoteStep(61, Length: 1), q.Groove[2].Ticks[1, 21]);
        Assert.Equal(new NoteStep(63, true, Length: 64), q.Groove[2].Ticks[1, 23]);

        Assert.True(Patch.FromJson("""{"Name":"OLD","Values":{}}""").Groove[0].Notes[0, 0].IsRest);
        var odd = Patch.FromJson("""{"Patterns":[null,{"Drums":{"KICK":null,"GONG":"x"},"Lines":{"BASS":"999 abc 40"}}]}""");
        Assert.Equal(40, odd.Groove[1].Notes[0, 2].Note);
        Assert.True(odd.Groove[1].Notes[0, 0].IsRest);
    }

    [Fact]
    public void EditingCopyingAndUndo()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(new Patch());
        app.SetDrum(0, 0, Hit.On);
        app.SetDrum(0, 1, Hit.On, newUndo: false); // same stroke
        app.SetNote(1, 3, new(64));
        app.CopyPattern();
        app.Set(ParamId.Pattern, 1);
        app.PastePattern();
        Assert.Equal(Hit.On, app.EditPattern.Drums[0, 1]);
        app.Undo(); app.Undo(); app.Undo();
        Assert.True(app.EditPattern.Notes[1, 3].IsRest);
        Assert.Equal(Hit.On, app.EditPattern.Drums[0, 1]);
        app.Undo();
        Assert.Equal(Hit.Off, app.EditPattern.Drums[0, 0]);
        Assert.Equal(Hit.Off, app.EditPattern.Drums[0, 1]);
    }

    [Fact]
    public void NotesMoveByScaleStepsAndStayInRange()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Set(ParamId.Scale, 2); app.Set(ParamId.ScaleRoot, 0); // C major
        Assert.Equal(65, app.Moved(1, new(64), 1).Note);
        Assert.Equal(72, app.Moved(1, new(60), 7).Note);
        app.Set(ParamId.Scale, 0);
        Assert.Equal(61, app.Moved(1, new(60), 1).Note);
        Assert.InRange(app.Moved(1, new(60), 500).Note, NoteStep.Lowest, NoteStep.Highest);
        Assert.InRange(app.Moved(1, new(60), -500).Note, NoteStep.Lowest, NoteStep.Highest);
    }

    [Fact]
    public void NewLinesFitTheScale()
    {
        var r = new Random(5);
        for (int scale = 2; scale < Scales.Names.Length; scale++)
            for (int i = 0; i < 50; i++)
            {
                var p = new Pattern();
                GrooveMaker.Lines(r, p, scale, i % 12);
                GrooveMaker.Beat(r, p);
                foreach (var n in p.Notes) if (!n.IsRest) Assert.Equal(n.Note, Scales.SnapMidi(n.Note, scale, i % 12));
                Assert.Equal(Hit.Accent, p.Drums[0, 0]);
            }
    }
}
