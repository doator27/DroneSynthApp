using DroneSynth.Core;
using DroneSynth.UI;
using Xunit;

namespace DroneSynth.Tests;

public sealed class StudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-studio-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private static Patch Quiet(int bpm, bool play)
    {
        var p = new Patch();
        p[ParamId.Volume1] = p[ParamId.Volume2] = p[ParamId.DelayMix] = p[ParamId.ReverbMix] = p[ParamId.DrumReverb] = 0;
        for (int l = 0; l < 3; l++)
        {
            int o = l * Params.LineStride;
            p[ParamId.LineEcho1 + o] = p[ParamId.LineReverb1 + o] = p[ParamId.LineReso1 + o] = p[ParamId.LineChord1 + o] = 0;
            p[ParamId.LineWave1 + o] = 0.5f; p[ParamId.LineCutoff1 + o] = 0.9f; p[ParamId.LineAttack1 + o] = 0;
        }
        p[ParamId.PhonesVolume] = 1; p[ParamId.Analog] = 0; p[ParamId.Play] = play ? 1 : 0; p[ParamId.Tempo] = bpm - 40;
        return p;
    }

    private static SynthEngine Warm(Patch p)
    {
        var e = new SynthEngine();
        var stopped = p.Clone();
        stopped[ParamId.Play] = 0;
        e.Load(stopped);
        for (int i = 0; i < 50; i++) e.Process(new float[960]);
        e.Load(p);
        return e;
    }

    private static float[] Run(SynthEngine e, float seconds)
    {
        var b = new float[(int)(seconds * SynthEngine.SampleRate) * 2];
        for (int i = 0; i < b.Length; i += 960) e.Process(b.AsSpan(i, Math.Min(960, b.Length - i)));
        return b.Where((_, i) => i % 2 == 0).ToArray();
    }

    private static float Peak(IEnumerable<float> x) => x.Max(MathF.Abs);
    private static float Hz(float[] x) => Enumerable.Range(1, x.Length - 1).Count(i => x[i - 1] < 0 && x[i] >= 0) * (float)SynthEngine.SampleRate / x.Length;

    /// <summary>How much of a note there is in a sound.</summary>
    private static double Level(float[] x, int note)
    {
        double w = 2 * Math.PI * Scales.MidiHz(note) / SynthEngine.SampleRate, a = 0, b = 0;
        for (int i = 0; i < x.Length; i++) { double hann = 1 - Math.Cos(2 * Math.PI * i / x.Length); a += x[i] * hann * Math.Cos(w * i); b += x[i] * hann * Math.Sin(w * i); }
        return Math.Sqrt(a * a + b * b) / x.Length;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void SeveralLeadKeysSoundTogetherAndLetGoOneByOne(int many)
    {
        var p = Quiet(120, false);
        p[ParamId.LeadPoly] = many;
        var e = Warm(p);
        int[] notes = [60, 65, 69, 74, 79, 82];
        foreach (int n in notes) { e.Groove.Key(1, n, true); Run(e, 0.1f); }
        var x = Run(e, 1)[12000..];
        foreach (int n in notes) Assert.Equal(many == 1 || n == 82, Level(x, n) > 0.002);
        Assert.True(Peak(x) < 0.9f);
        if (many == 0) return;
        e.Groove.Key(1, 65, false);
        e.Groove.Key(1, 82, false);
        Run(e, 0.6f);
        x = Run(e, 1);
        foreach (int n in notes) Assert.Equal(n is not (65 or 82), Level(x, n) > 0.002);
        e.Groove.AllKeysUp();
        for (int n = 50; n < 66; n++) e.Groove.Key(1, n, true); // more than there are voices
        Run(e, 0.5f);
        for (int n = 50; n < 66; n++) e.Groove.Key(1, n, false);
        Assert.True(Peak(Run(e, 1)[^4800..]) < 0.001f, "still ringing");
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void WrittenLeadNotesRingOverEachOther(int many, bool slide)
    {
        var p = Quiet(120, true); // a sixteenth is 0.125 s
        p[ParamId.LeadPoly] = many;
        p.Groove[0].Ticks[1, 0] = new(60, Length: 48);   // twelve sixteenths
        p.Groove[0].Ticks[1, 16] = new(67, Slide: slide, Length: 16); // from the fifth to the ninth
        var e = new SynthEngine(1);
        e.Load(p);
        var x = Run(e, 2);
        float[] At(double from, double to) => x[(int)(from * 48000)..(int)(to * 48000)];
        bool over = many == 1 && !slide;
        Assert.True(Level(At(0.1, 0.45), 60) > 0.002);
        Assert.True(Level(At(0.65, 0.95), 67) > 0.002);
        Assert.Equal(over, Level(At(0.65, 0.95), 60) > 0.002);
        Assert.Equal(over, Level(At(1.2, 1.45), 60) > 0.002);
        Assert.True(Level(At(1.3, 1.45), 67) < 0.001);
        Assert.True(Peak(At(1.85, 1.98)) < 0.002f, "still ringing");
    }

    [Fact]
    public void PlayedKeysSoundWithoutTheClockHoldAndLetGo()
    {
        var one = Quiet(120, false);
        one[ParamId.LeadPoly] = 0;
        var e = Warm(one);
        e.Groove.Key(1, 69, true);
        Assert.InRange(Hz(Run(e, 1.5f)[24000..]), 438, 442);
        Assert.True(Peak(Run(e, 3)[^4800..]) > 0.02f, "a held key should stay on");
        e.Groove.Key(1, 81, true);
        Assert.InRange(Hz(Run(e, 1)[12000..]), 877, 883);
        e.Groove.Key(1, 81, false); // back to the key still held
        Assert.InRange(Hz(Run(e, 1)[24000..]), 438, 442);
        e.Groove.Key(1, 69, false);
        Assert.True(Peak(Run(e, 1)[^4800..]) < 0.001f, "still ringing");
    }

    [Fact]
    public void HoldKeepsKeysUntilPlayedAgainOrSwitchedOff()
    {
        var p = Quiet(120, false);
        p[ParamId.Hold] = 1;
        var e = Warm(p);
        void Tap(int n) { e.Groove.Key(0, n, true); e.Groove.Key(0, n, false); }
        Tap(57);
        Assert.True(Peak(Run(e, 3)[^4800..]) > 0.02f);
        Tap(57);
        Assert.True(Peak(Run(e, 1)[^4800..]) < 0.001f);
        Tap(57);
        Run(e, 1);
        p[ParamId.Hold] = 0;
        e.Load(p);
        Assert.True(Peak(Run(e, 1)[^4800..]) < 0.001f);
    }

    [Fact]
    public void ArpOrder()
    {
        int[] c = [60, 64, 67];
        int[] Play(int mode, int octaves, int n) => Enumerable.Range(0, n).Select(k => Arpeggiator.Note(c, mode, octaves, k, k * 7919)).ToArray();
        Assert.Equal([60, 64, 67, 72, 76, 79, 60], Play(1, 2, 7));
        Assert.Equal([67, 64, 60, 67], Play(2, 1, 4));
        Assert.Equal([60, 64, 67, 64, 60, 64], Play(3, 1, 6));
        Assert.All(Play(4, 2, 50), n => Assert.Contains(n, new[] { 60, 64, 67, 72, 76, 79 }));
        Assert.Equal(60, Arpeggiator.Note([60], 3, 1, 5, 0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ArpPlaysHeldKeysInTimeAndStops(bool clock)
    {
        var p = Quiet(150, clock); // a sixteenth is 0.1 s
        p[ParamId.ArpMode] = 1; p[ParamId.ArpOctaves] = 0; p[ParamId.ArpGate] = 1;
        var e = Warm(p);
        e.Groove.Key(1, 69, true);
        e.Groove.Key(1, 81, true);
        var x = Run(e, 1);
        Assert.InRange(Hz(x[1440..4320]), 400, 480);
        Assert.InRange(Hz(x[6240..9120]), 840, 920);
        Assert.InRange(Hz(x[11040..13920]), 400, 480);
        e.Groove.AllKeysUp();
        Assert.True(Peak(Run(e, 1)[^4800..]) < 0.001f);
    }

    [Fact]
    public void ArpBreaksUpTheLinesOwnSteps()
    {
        var p = Quiet(150, true);
        p[ParamId.ArpMode] = 1; p[ParamId.ArpOctaves] = 1; p[ParamId.ArpGate] = 1;
        p.Groove[0].Line(1, "69 - - - - - - - - - - - - - - -");
        var x = Run(Warm(p), 0.4f);
        Assert.InRange(Hz(x[1440..4320]), 400, 480);
        Assert.InRange(Hz(x[6240..9120]), 840, 920); // an octave up
    }

    [Fact]
    public void PlayedNotesAreRecordedOnTheNearestStepWithoutSoundingTwice()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        var p = Quiet(60, false); // a sixteenth is 0.25 s
        app.Load(p);
        app.Set(ParamId.KeyTarget, 4);
        app.Set(ParamId.LiveRecord, 1);
        Run(app.Engine, 1);
        app.Set(ParamId.Play, 1);
        Run(app.Engine, 0.30f); // just after step 2
        app.NoteOn(64);
        Run(app.Engine, 0.05f);
        app.NoteOff(64);
        Run(app.Engine, 0.6f - 0.14f + 0.13f); // 0.94 s: just before step 5
        app.NoteOn(67);
        Run(app.Engine, 0.02f);
        app.NoteOff(67);
        app.Update();
        var row = Enumerable.Range(0, 16).Select(i => (int)app.EditPattern.Notes[1, i].Note).ToArray();
        Assert.Equal([0, 64, 0, 0, 67, 0], row.Take(6));
        app.Undo();
        Assert.True(app.EditPattern.Notes[1, 1].IsRest);
    }

    [Theory]
    [InlineData(0, 4, 8)]   // nearest sixteenth, 0.45 s is about two
    [InlineData(2, 5, 7)]   // nearest 64th
    public void RecordingKeepsHowLongAKeyWasHeld(int grid, int tick, int length)
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(Quiet(60, false)); // a 64th is 1/16 s
        app.Set(ParamId.KeyTarget, 4);
        app.Set(ParamId.LiveRecord, 1);
        app.Set(ParamId.NoteGrid, grid);
        Run(app.Engine, 1);
        app.Set(ParamId.Play, 1);
        Run(app.Engine, 0.32f);
        app.NoteOn(64);
        Run(app.Engine, 0.45f);
        app.NoteOff(64);
        Run(app.Engine, 0.1f);
        app.Update();
        Assert.Equal(new NoteStep(64, Length: (byte)length), app.EditPattern.Ticks[1, tick]);
        Assert.Single(Enumerable.Range(0, 64), t => !app.EditPattern.Ticks[1, t].IsRest);
        app.Undo(); // note and length together
        Assert.True(app.EditPattern.Ticks[1, tick].IsRest);
    }

    [Fact]
    public void PlayingALineLeavesTheDronesAlone()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(new Patch());
        app.NoteOn(65); app.NoteOff(65);
        float volts = app.Engine.KeyVolts;
        app.Set(ParamId.KeyTarget, 3);
        app.NoteOn(40);
        Assert.Equal(40, app.Note);
        Assert.Equal(volts, app.Engine.KeyVolts);
        app.Set(ParamId.KeyTarget, 0);
        Assert.Equal(65, app.Note);
    }

    [Fact]
    public void SongFollowsItsSlotsThenStops()
    {
        var p = Quiet(200, true); // a bar is 1.2 s
        p[ParamId.Chain] = 4; p[ParamId.SongEnd] = 1;
        p.Groove.SongText = "B2 - A1:Drums C1:Drones";
        for (int i = 0; i < 4; i++) p.Groove[i].Drum(0, "X...X...X...X...").Line(0, "45");
        var e = Warm(p);
        var seen = new List<(int, int)>();
        for (int i = 0; i < 4; i++) { Run(e, i == 0 ? 0.6f : 1.2f); seen.Add((e.Groove.SongPosition, e.Groove.PlayingPattern)); }
        Assert.Equal([(0, 1), (0, 1), (2, 0), (3, 2)], seen);
        Assert.False(e.Groove.Finished);
        Assert.True(Peak(Run(e, 0.3f)) < 0.02f, "only the drones in the last slot");
        Run(e, 0.6f);
        Assert.True(e.Groove.Finished);
        Assert.Equal(-1, e.Groove.Step);

        p[ParamId.SongEnd] = 0;
        e = Warm(p);
        Run(e, 1.2f * 4 + 0.3f);
        Assert.Equal(0, e.Groove.SongPosition);
    }

    [Fact]
    public void PlayCanStartAtAnyBarOrSlot()
    {
        var p = Quiet(200, true); // a bar is 1.2 s
        p.Groove[0].SetBars(40);
        p.Groove.SetMeter(Groove.Ride, Array.FindIndex(Meter.All, m => m.Name == "3/4"));
        var e = Warm(p);
        e.Groove.StartFrom(33); // while it plays
        Run(e, 0.6f);
        Assert.Equal(33, e.Groove.Tick / Groove.Ticks);
        Assert.InRange(e.Groove.TickOf(Groove.Ride) - 33 * 64 % p.Groove[0].EndOf(Groove.Ride), 20, 44);
        Run(e, 1.2f);
        Assert.Equal(34, e.Groove.Tick / Groove.Ticks);
        Run(e, 1.2f * 6);
        Assert.Equal(0, e.Groove.Tick / Groove.Ticks);

        p[ParamId.Chain] = 4;
        p.Groove.SongText = string.Join(' ', Enumerable.Repeat("B1", 30)) + " A40 C1";
        for (int i = 1; i < 4; i++) p.Groove[i].Drum(0, "X...");
        e = Warm(p);
        e.Groove.StartFrom(38, 30);
        Run(e, 0.6f);
        Assert.Equal((30, 0, 38), (e.Groove.SongPosition, e.Groove.PlayingPattern, e.Groove.Tick / Groove.Ticks));
        Run(e, 1.2f);
        Assert.Equal((30, 39), (e.Groove.SongPosition, e.Groove.Tick / Groove.Ticks));
        Run(e, 1.2f);
        Assert.Equal((31, 2), (e.Groove.SongPosition, e.Groove.PlayingPattern));
        Run(e, 1.2f);
        Assert.Equal(0, e.Groove.SongPosition);
    }

    [Fact]
    public void PlayingGoesOnWhenTheMusicGetsShorter()
    {
        var p = Quiet(200, true);
        p.Groove[0].SetBars(60);
        var e = Warm(p);
        e.Groove.StartFrom(55);
        Run(e, 0.6f);
        var brief = p.Clone();
        brief.Groove[0].CopyFrom(new Pattern().Drum(0, "X..."));
        e.Load(brief);
        Run(e, 3f);
        Assert.InRange(e.Groove.Tick, 0, 63);
        p[ParamId.Chain] = 4;
        p.Groove.SongText = string.Join(' ', Enumerable.Repeat("A1", 40));
        e = Warm(p);
        e.Groove.StartFrom(0, 38);
        Run(e, 0.6f);
        brief[ParamId.Chain] = 4;
        brief.Groove.SongText = "A1 A1";
        e.Load(brief);
        Run(e, 3f);
        Assert.InRange(e.Groove.SongPosition, 0, 1);
    }

    [Fact]
    public void AnEmptySongPlaysTheShownPattern()
    {
        var p = Quiet(200, true);
        p[ParamId.Chain] = 4; p[ParamId.Pattern] = 2;
        var e = Warm(p);
        Run(e, 0.3f);
        Assert.Equal(2, e.Groove.PlayingPattern);
    }

    [Fact]
    public void GrabTakesExactlyOneBarAndTheSamplerPlaysItBack()
    {
        var store = new PresetStore(_dir);
        using var app = new Controller(new SynthEngine(), store);
        app.Grab(0);
        Assert.Null(app.Patch.Samples[0]); // nothing heard yet
        var p = Quiet(150, true); // a bar is 1.6 s
        p.Groove[0].Drum(0, "X...............");
        app.Load(p);
        Run(app.Engine, 4);
        app.Grab(1);
        string name = Assert.Single(store.Samples());
        Assert.Equal(name, app.Patch.Samples[1]);
        var s = store.LoadSample(name);
        Assert.InRange(s.Frames, 76800 - 64, 76800 + 64);
        Assert.True(Peak(s.Data[..9600]) > 0.1f, "the bar should start with its kick");

        app.Set(ParamId.DrumOn1, 1);
        Run(app.Engine, 3);
        app.SetDrum(Groove.DrumCount + 1, 4, Hit.On);
        Assert.True(Peak(Run(app.Engine, 1.7f)) > 0.05f);
        app.SetSample(1, null);
        Run(app.Engine, 2);
        Assert.True(Peak(Run(app.Engine, 1.7f)) < 0.002f);
        app.Undo();
        Assert.Equal(name, app.Patch.Samples[1]);
    }

    [Fact]
    public void SampleTuneChangesPitch()
    {
        var p = Quiet(60, false);
        var tone = new float[96000 * 2];
        for (int i = 0; i < 96000; i++) tone[i * 2] = tone[i * 2 + 1] = 0.5f * MathF.Sin(2 * MathF.PI * 300 * i / 24000f);
        foreach (var (tune, hz) in new[] { (0.5f, 300f), (0.75f, 600f), (0.25f, 150f) })
        {
            p[ParamId.SampleTune1] = tune;
            var e = Warm(p);
            e.Groove.SetSample(0, new("tone", tone, 24000)); // half rate file: played at its true pitch
            e.Groove.Audition(Groove.DrumCount);
            Assert.InRange(Hz(Run(e, 1)[4800..]), hz - 4, hz + 4);
        }
    }

    [Theory]
    [InlineData(1, 8, 1)] [InlineData(1, 16, 1)] [InlineData(1, 16, 2)] [InlineData(1, 24, 2)] [InlineData(1, 32, 6)] [InlineData(3, 32, 2)]
    public void ReadsCommonWavKinds(int format, int bits, int channels)
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "a.wav");
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int width = bits / 8, bytes = 100 * channels * width;
            w.Write("RIFF"u8); w.Write(0); w.Write("WAVE"u8);
            w.Write("junk"u8); w.Write(3); w.Write(new byte[4]); // odd sized chunk with padding
            w.Write("fmt "u8); w.Write(16); w.Write((short)format); w.Write((short)channels); w.Write(44100); w.Write(44100 * width * channels); w.Write((short)(width * channels)); w.Write((short)bits);
            w.Write("data"u8); w.Write(bytes + 5000); // claims more than there is
            for (int i = 0; i < 100 * channels; i++)
            {
                double v = i % channels == 0 ? 0.5 : -0.5;
                if (format == 3) w.Write((float)v);
                else if (bits == 8) w.Write((byte)(128 + v * 128));
                else { int n = (int)(v * Math.Pow(2, bits - 1)); for (int k = 0; k < width; k++) w.Write((byte)(n >> (8 * k))); }
            }
        }
        var s = WavFile.Read(path, "a");
        Assert.Equal(100, s.Frames);
        Assert.Equal(0.5f, s.Data[198], 2);
        Assert.Equal(channels == 1 ? 0.5f : -0.5f, s.Data[199], 2);
    }

    [Fact]
    public void BadSampleFilesAndNamesAreReportedNotFatal()
    {
        var store = new PresetStore(_dir);
        Directory.CreateDirectory(store.SamplesFolder);
        File.WriteAllText(Path.Combine(store.SamplesFolder, "bad.wav"), "not a wav at all");
        File.WriteAllBytes(Path.Combine(store.SamplesFolder, "short.wav"), "RIFF\0\0\0\0WAVEfmt "u8.ToArray());
        using var app = new Controller(new SynthEngine(), store);
        foreach (string name in new[] { "bad", "short", "missing", "../last-session" })
        {
            app.SetSample(0, name);
            Assert.StartsWith("Couldn't load sample", app.Message);
        }
    }

    [Fact]
    public void SongAndSamplesSurviveSaving()
    {
        var p = new Patch();
        p.Groove.SongText = "A2 - B16:Lines X3 C D1:Nope";
        p.Samples[2] = "my loop";
        var q = Patch.FromJson(p.ToJson());
        Assert.Equal(p.Groove.Song, q.Groove.Song);
        Assert.Equal(p.Samples, q.Samples);
        Assert.Equal(new SongSlot(2, 16, Parts.Lines), q.Groove.Song[2]);
        Assert.Equal([1, 0, 2, 0, 0, 4], q.Groove.Song.Take(6).Select(s => (int)s.Pattern));
    }
}
