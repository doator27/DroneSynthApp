using DroneSynth.Core;
using Xunit;

namespace DroneSynth.Tests;

/// <summary>Twelve drums, ready-made sounds, longer patterns, clips, and MIDI velocity, pedal and pads.</summary>
public sealed class KitTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-kit-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private sealed class FakeMidi : IMidiInput
    {
        public IReadOnlyList<string> Devices => ["test"];
        public event Action<MidiMessage>? Received;
        public void Send(int a, int b, int c) => Received?.Invoke(new(a, b, c));
        public void Rescan() { }
        public void Dispose() { }
    }

    /// <summary>Dry and without drones, at 150 beats a minute: a sixteenth is 0.1 s and a bar 1.6 s.</summary>
    private static Patch Quiet()
    {
        var p = new Patch();
        p[ParamId.Volume1] = p[ParamId.Volume2] = p[ParamId.DelayMix] = p[ParamId.ReverbMix] = p[ParamId.DrumReverb] = 0;
        for (int l = 0; l < 3; l++) p[ParamId.LineEcho1 + l * Params.LineStride] = p[ParamId.LineReverb1 + l * Params.LineStride] = 0;
        p[ParamId.PhonesVolume] = 1; p[ParamId.Analog] = 0; p[ParamId.Tempo] = 150 - 40;
        return p;
    }
    private static SynthEngine Warm(Patch p, bool play = true)
    {
        var e = new SynthEngine();
        float on = play ? 1 : 0;
        p[ParamId.Play] = 0;
        e.Load(p);
        Run(e, 0.5f);
        e.SetParam(ParamId.Play, on);
        return e;
    }
    private static float[] Run(SynthEngine e, float seconds)
    {
        var all = new float[(int)(seconds * 100) * 480];
        var b = new float[960];
        for (int i = 0; i < all.Length; i += 480) { e.Process(b); for (int k = 0; k < 480; k++) all[i + k] = b[k * 2]; }
        return all;
    }
    private static float Peak(ReadOnlySpan<float> x) { float m = 0; foreach (float v in x) m = MathF.Max(m, MathF.Abs(v)); return m; }
    private static float Bright(float[] x) { float d = 0, a = 1e-9f; for (int i = 1; i < x.Length; i++) { d += MathF.Abs(x[i] - x[i - 1]); a += MathF.Abs(x[i]); } return d / a; }

    private static float[] Hit(DrumKit kit, int drum, float seconds)
    {
        Span<float> l = stackalloc float[Groove.RowCount], r = stackalloc float[Groove.RowCount];
        var x = new float[(int)(48000 * seconds)];
        kit.Trigger(drum, 1f);
        for (int i = 0; i < x.Length; i++) { kit.Step(l, r); x[i] = l[drum] + r[drum]; }
        return x;
    }

    [Fact]
    public void EveryDrumSoundIsHeardAndNoneIsTooLoud()
    {
        for (int d = 0; d < Groove.DrumCount; d++)
        {
            var tones = Tones.ForDrum(d);
            Assert.True(tones.Length >= 11);
            Assert.Equal(tones.Length, tones.Select(t => t.Name).Distinct().Count());
            var sounds = new List<float[]>();
            foreach (var t in tones)
            {
                var p = new Patch();
                foreach (var (id, v) in t.Values) p[id] = v;
                Assert.True(t.Matches(p), $"{t.Name} asks for a value a control can't have");
                var kit = new DrumKit(48000);
                kit.Set(d, p[ParamId.DrumLevel1 + d], p[ParamId.DrumTune1 + d], p[ParamId.DrumDecay1 + d], (int)p[ParamId.DrumSound1 + d]);
                var x = Hit(kit, d, 0.3f);
                Assert.All(x, v => Assert.True(float.IsFinite(v)));
                Assert.InRange(Peak(x), 0.05f, 2.6f);
                Assert.True(sounds.All(o => o.Zip(x).Any(q => MathF.Abs(q.First - q.Second) > 0.01f)), $"{Groove.DrumNames[d]} {t.Name} sounds like another");
                sounds.Add(x);
            }
        }
    }

    [Fact]
    public void TomsHaveThreePitchesAndCymbalsRing()
    {
        var p = new Patch();
        var kit = new DrumKit(48000);
        for (int d = 0; d < Groove.DrumCount; d++) kit.Set(d, 1, p[ParamId.DrumTune1 + d], p[ParamId.DrumDecay1 + d], 0);
        float Pitch(int d)
        {
            var x = Hit(kit, d, 0.35f)[4800..];
            int n = 0;
            for (int i = 1; i < x.Length; i++) if (x[i - 1] < 0 && x[i] >= 0) n++;
            return n / (x.Length / 48000f);
        }
        float low = Pitch(Groove.LowTom), mid = Pitch(Groove.Tom), high = Pitch(Groove.HighTom);
        Assert.True(low * 1.2f < mid && mid * 1.2f < high, $"{low} {mid} {high}");
        float[] crash = Hit(kit, Groove.Crash, 1f), ride = Hit(kit, Groove.Ride, 1f), hat = Hit(kit, Groove.Hat, 1f);
        Assert.True(Peak(crash[24000..]) > 0.02f && Peak(ride[24000..]) > 0.01f);
        Assert.True(Peak(hat[24000..]) < 0.001f);
        Assert.True(Bright(crash) > 0.4f && Bright(ride) > 0.2f);
    }

    [Fact]
    public void LineAndDroneSoundsWorkEverywhere()
    {
        var jobs = Enumerable.Range(0, 3).SelectMany(l => Tones.ForLine(l).Select(t => (l, t))).Concat(Enumerable.Range(0, 2).SelectMany(d => Tones.ForDrone(d).Select(t => (l: 3 + d, t)))).ToList();
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 3 }, job =>
        {
            var (l, t) = job;
            var p = Quiet();
            foreach (var (id, v) in t.Values) p[id] = v;
            Assert.True(t.Matches(p), t.Name);
            if (l >= 3) p[l == 3 ? ParamId.Volume1 : ParamId.Volume2] = 0.6f;
            else p.Groove[0].Line(l, $"{Groove.HomeNotes[l]}:32 - - - - - - -");
            var x = Run(Warm(p), 1.6f);
            Assert.All(x, v => Assert.True(float.IsFinite(v)));
            Assert.InRange(Peak(x), 0.01f, 1f);
        });
    }

    [Fact]
    public void LongPatternsPlayEveryBarAndTakeTurns()
    {
        var p = Quiet();
        p.Groove[0].SetBars(2);
        p.Groove[0].Hits[Groove.Kick, 64 + 16] = Core.Hit.Accent; // only in the second bar, on its second beat
        p.Groove[1].Hits[Groove.Snare, 0] = Core.Hit.Accent;
        p[ParamId.Chain] = 1; // A then B
        var x = Run(Warm(p), 6.4f);
        bool Heard(float at) => Peak(x.AsSpan((int)(at * 48000), 2400)) > 0.05f;
        Assert.Equal([false, false, true, true, false, false], new[] { 0.01f, 0.41f, 2.01f, 3.21f, 4.81f, 5.61f }.Select(Heard)); // A takes 3.2 s, B 1.6
        Assert.False(Peak(x.AsSpan(0, 90000)) > 0.001f);

        p[ParamId.Chain] = 4;
        p.Groove.SongText = "A2 B1";
        x = Run(Warm(p), 5f);
        Assert.True(Heard(2.01f) && Heard(3.21f) && !Heard(0.41f));
    }

    [Fact]
    public void RollsPlayFourTimesInASixteenth()
    {
        var p = Quiet();
        p[ParamId.DrumDecay1 + Groove.Rim] = 0; p[ParamId.DrumTune1 + Groove.Rim] = 1;
        for (int t = 0; t < 4; t++) p.Groove[0].Hits[Groove.Rim, 16 + t] = Core.Hit.Accent;
        var x = Run(Warm(p), 0.7f);
        for (int t = 0; t < 4; t++)
        {
            int at = (int)((0.4f + t * 0.025f) * 48000);
            Assert.True(Peak(x.AsSpan(at, 400)) > 4 * Peak(x.AsSpan(at + 900, 200)), $"hit {t}");
        }
    }

    [Fact]
    public void EverythingNewIsSavedAndOldFilesStillLoad()
    {
        var p = new Patch();
        p[ParamId.DrumSound9] = 3; p[ParamId.TrackGroupCrash] = 4; p[ParamId.TrackGroup9] = 5;
        var g = p.Groove[2];
        g.SetBars(4);
        g.Hits[Groove.Crash, 255] = Core.Hit.Accent; g.Hits[Groove.Snare, 3] = Core.Hit.Maybe; g.Hits[Groove.Kick, 192] = Core.Hit.On;
        g.Ticks[2, 130] = new NoteStep(48, true, false, 200).With(60).With(55).With(63);
        var q = Patch.FromJson(p.ToJson());
        Assert.Equal(p.Values, q.Values);
        Assert.Equal(4, q.Groove[2].Bars);
        Assert.Equal(1, q.Groove[0].Bars);
        Assert.Equal(g.Hits, q.Groove[2].Hits);
        Assert.Equal(g.Ticks, q.Groove[2].Ticks);
        Assert.Equal([48, 55, 60, 63], q.Groove[2].Ticks[2, 130].All().Select(b => (int)b));

        var old = Patch.FromJson("""{"Values":{"TrackGroup9":4,"KeyTarget":5},"Patterns":[{"Drums":{"KICK":"X...X...X...X...","SMP 1":"..x............."},"Lines":{"BASS":"33 -"}}]}""");
        Assert.Equal(4, Mix.GroupOf(old, Groove.DrumCount)); // the ninth track used to be sample 1, and still is
        Assert.Equal(1, Mix.GroupOf(old, Groove.LowTom));
        Assert.Equal("..x.............", old.Groove[0].DrumText(Groove.DrumCount));
        Assert.Equal("X...X...X...X...", old.Groove[0].DrumText(Groove.Kick));
        Assert.Equal(1, old.Groove[0].Bars);
    }

    [Fact]
    public void ChangingTheLengthRepeatsTheMusicAndForgetsNothing()
    {
        var p = new Pattern().Drum(0, "X...x...").Line(0, "33:8 - 36");
        p.SetBars(4);
        Assert.Equal(string.Concat(Enumerable.Repeat("X...x...X...x...", 4)), p.DrumText(0));
        Assert.Equal(33, p.Notes[0, 48].Note);
        p.Hits[1, 100] = Core.Hit.On;
        p.SetBars(1); p.SetBars(4);
        Assert.Equal(Core.Hit.On, p.Hits[1, 100]);
    }

    [Fact]
    public void PatternsAndSongsCanBeAsLongAsYouLike()
    {
        var p = new Patch();
        var g = p.Groove[1];
        g.SetBars(2);
        g.Drums[0, 0] = g.Drums[1, 16] = Core.Hit.On;
        for (int bars = 3; bars <= 7; bars++) g.SetBars(bars); // a bar at a time goes on with both bars in turn
        for (int bar = 0; bar < 7; bar++) Assert.Equal((bar % 2 == 0, bar % 2 == 1), (g.Drums[0, bar * 16] == Core.Hit.On, g.Drums[1, bar * 16] == Core.Hit.On));
        g.SetBars(9999);
        Assert.Equal(Groove.MaxBars, g.Bars);
        g.Ticks[1, 200 * 64 + 5] = new(60, Length: 64 * 30);
        p.Groove.SongText = string.Join(' ', Enumerable.Range(0, 500).Select(i => $"{"ABCD"[i % 4]}{i % 256 + 1}"));
        var q = Patch.FromJson(p.ToJson());
        Assert.Equal(g.Bars, q.Groove[1].Bars);
        Assert.Equal(g.Ticks[1, 200 * 64 + 5], q.Groove[1].Ticks[1, 200 * 64 + 5]);
        Assert.Equal(g.DrumText(0), q.Groove[1].DrumText(0));
        Assert.Equal(500, q.Groove.SongUsed);
        Assert.Equal(p.Groove.SongText, q.Groove.SongText);
        Assert.Equal(p.Groove.SongText, p.Clone().Groove.SongText);

        g.SetBars(3);
        Assert.Equal(new Pattern().Capacity, new Patch().Groove[0].Capacity);
        g.SetBars(256);
        Assert.Equal(60, g.Ticks[1, 200 * 64 + 5].Note); // what was cut off comes back
        g.CopyFrom(new Pattern());
        g.SetBars(256);
        Assert.True(g.Ticks[1, 200 * 64 + 5].IsRest);
    }

    [Fact]
    public void ManyStepsBackInALongPatternDoNotFillTheMemory()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.SetBars(256);
        for (int i = 0; i < 150; i++) app.SetHit(0, i * 7, Core.Hit.Maybe);
        long used = GC.GetTotalMemory(true);
        Assert.True(used < 400_000_000, $"{used / 1e6:0} MB");
        for (int i = 149; i >= 140; i--) { Assert.Equal(Core.Hit.Maybe, app.EditPattern.Hits[0, i * 7]); app.Undo(); Assert.Equal(Core.Hit.Off, app.EditPattern.Hits[0, i * 7]); }
    }

    [Fact]
    public void ReadyMadeClipsFitEveryKey()
    {
        for (int i = 0; i < ClipLibrary.All.Length; i++)
            for (int scale = 0; scale < Scales.All.Length; scale++)
                for (int line = 0; line < 3; line++)
                {
                    var c = ClipLibrary.Make(i, line, scale, 7);
                    bool drums = ClipLibrary.All[i].Kind is ClipKind.Beat or ClipKind.Fill;
                    Assert.Equal(drums, c.IsDrums);
                    Assert.True(c.Length is > 0 and <= Groove.MaxTicks && (drums || c.Length % Groove.Ticks == 0), $"{c.Name} is {c.Length} long");
                    Assert.True(c.Hits.Count + c.Notes.Count > 0);
                    Assert.All(c.Hits, h => Assert.InRange(h.Tick, 0, c.Length - 1));
                    Assert.All(c.Hits, h => Assert.InRange(h.Row, 0, Groove.DrumCount - 1));
                    foreach (var (tick, note) in c.Notes)
                    {
                        Assert.InRange(tick, 0, c.Length - 1);
                        foreach (byte n in note.All())
                        {
                            Assert.InRange(n, NoteStep.Lowest, NoteStep.Highest);
                            Assert.Equal(n, Scales.SnapMidi(n, scale < 2 ? 3 : scale, 7));
                        }
                    }
                }
        var chords = ClipLibrary.Make(Array.FindIndex(ClipLibrary.All, c => c.Name == "1 6 3 7"), 2, 3, 9);
        string[] roots = ["A", "F", "C", "G"]; // in A minor
        for (int i = 0; i < 4; i++) Assert.StartsWith(roots[i], NoteNames.Of(chords.Notes[i].Note[0]));
    }

    [Fact]
    public void ClipsGoWhereTheyArePutAndCanRepeat()
    {
        var p = new Pattern().Drum(0, "x").Drum(1, "x");
        var fill = Clip.From("f", new Pattern().Drum(Groove.HighTom, "X..............."), -1, 0, 32);
        fill.PutInto(p, -1, 32);
        Assert.Equal("xxxxxxxx........", p.DrumText(0));
        Assert.Equal("........X.......", p.DrumText(Groove.HighTom));
        var notes = Clip.From("n", new Pattern().Line(0, "33 - 36 -"), 0, 0, 16);
        notes.PutInto(p, 2, 0, fill: true);
        Assert.Equal(p.LineText(2), string.Join(' ', Enumerable.Repeat("33 - 36 -", 4)));
        Assert.Equal("xxxxxxxx........", p.DrumText(0));
        Clip.From("n", p, 2, 0, 64).PutInto(p, 1, 64); // past the end: the pattern grows
        Assert.Equal(2, p.Bars);
        Assert.Equal(33, p.Notes[1, 16].Note);
        Assert.True(p.Notes[1, 0].IsRest);
    }

    [Fact]
    public void ClipsAreKeptOnDisk()
    {
        var store = new PresetStore(_dir);
        var p = new Pattern().Drum(3, "/x.X?");
        store.SaveClip("My roll", Clip.From("a", p, -1, 0, 16));
        p.Ticks[1, 5] = new NoteStep(60, true, true, 12).With(67);
        store.SaveClip("My tune", Clip.From("b", p, 1, 4, 20));
        Assert.Equal(["My roll", "My tune"], store.Clips());
        Assert.Equal(12, store.LoadClip("My roll").Hits.Count);
        var tune = store.LoadClip("My tune");
        Assert.Equal((1, p.Ticks[1, 5]), Assert.Single(tune.Notes));
        Assert.Equal(16, tune.Length);
        File.WriteAllText(Path.Combine(_dir, "clips", "bad.json"), """{"Length":9999,"Hits":[{"Drum":"KICK","At":-4,"Hit":1}]}""");
        Assert.Throws<System.Text.Json.JsonException>(() => store.LoadClip("bad"));
        store.DeleteClip("My roll");
        Assert.DoesNotContain("My roll", store.Clips());
    }

    [Fact]
    public void PlayingHarderIsLouder()
    {
        float Loud(float velocity)
        {
            var e = Warm(Quiet(), false);
            e.Groove.Key(1, 69, true, velocity);
            return Peak(Run(e, 0.3f));
        }
        Assert.True(Loud(0.3f) * 1.8f < Loud(1f));
    }

    [Fact]
    public void ThePedalHoldsNotesAndPadsPlayDrums()
    {
        var midi = new FakeMidi();
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir), midi);
        var p = Quiet();
        p[ParamId.LineDecay2] = 1;
        app.Load(p);
        app.Set(ParamId.KeyTarget, 4);
        Run(app.Engine, 0.5f);
        midi.Send(0x90, 69, 100);
        midi.Send(0xB0, 64, 127);
        midi.Send(0x80, 69, 0);
        Run(app.Engine, 0.5f);
        Assert.True(Peak(Run(app.Engine, 0.3f)) > 0.05f, "the pedal should hold it");
        midi.Send(0xB0, 64, 0);
        Run(app.Engine, 1f);
        Assert.True(Peak(Run(app.Engine, 0.3f)) < 0.002f, "and let it go");

        midi.Send(0x99, 36, 127); // a pad on the drum channel, whatever the keys play
        Assert.True(Peak(Run(app.Engine, 0.3f)) > 0.1f);
        Run(app.Engine, 2f);
        app.Set(ParamId.KeyTarget, 6);
        Assert.Equal(-1, app.KeyLine);
        midi.Send(0x90, 38, 127);
        Assert.True(Peak(Run(app.Engine, 0.3f)) > 0.1f);
        Assert.Equal([0, 1, 3, 4, 10, 11, 8, 9, Groove.DrumCount], new[] { 36, 38, 42, 46, 49, 51, 41, 50, 60 }.Select(Controller.RowFor));
        Assert.All(Enumerable.Range(0, 128), n => Assert.InRange(Controller.RowFor(n), 0, Groove.RowCount - 1));
    }

    [Fact]
    public void PadsAreRecordedIntoTheRightBar()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(Quiet());
        app.SetBars(2);
        app.Set(ParamId.LiveRecord, 1);
        Run(app.Engine, 0.5f);
        app.Set(ParamId.Play, 1);
        Run(app.Engine, 2.01f); // a little after the second beat of bar two
        app.Strike(Groove.Crash, 1f);
        Run(app.Engine, 0.05f);
        app.Strike(Groove.LowTom);
        Run(app.Engine, 0.02f);
        app.Update();
        Assert.Equal(Core.Hit.Accent, app.EditPattern.Hits[Groove.Crash, 64 + 16]);
        Assert.Equal(1, app.EditPattern.Hits.Cast<Hit>().Count(h => h == Core.Hit.On)); // the tom, played softer
        Assert.Contains(app.EditPattern.Hits[Groove.LowTom, 64 + 20], new[] { Core.Hit.On, Core.Hit.Off });
    }

    [Fact]
    public void WithLateHeadphonesWhatIsHeardCounts()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(Quiet());
        app.SetBars(2);
        app.Set(ParamId.LiveRecord, 1);
        var e = app.Engine;
        long made = 0, second = System.Diagnostics.Stopwatch.Frequency;
        e.Listening.Clock = () => made * second / SynthEngine.SampleRate; // time passes as sound is made
        const int late = SynthEngine.SampleRate * 2 / 5;                  // one beat
        var b = new float[960];
        void Go(double seconds) { for (int i = 0; i < seconds * 100; i++) { e.Process(b); made += 480; e.Listening.Report(late); } }
        Assert.Equal(0, e.Listening.Behind);
        Go(0.5);
        Assert.InRange(e.Listening.Behind, late - 2, late + 2);
        app.Set(ParamId.Play, 1);
        Go(0.35);
        Assert.Equal(-1, e.Groove.Step); // nothing heard yet
        Go(0.1);
        Assert.Equal(0, e.Groove.Step);
        Go(1.96); // the second beat of bar two has just been heard; the engine is a beat further
        Assert.InRange(e.Groove.Tick, 80, 81);
        app.Strike(Groove.Crash, 1f);
        Go(0.02);
        app.Update();
        Assert.Equal(Core.Hit.Accent, app.EditPattern.Hits[Groove.Crash, 64 + 16]);
        Assert.Equal(1, app.EditPattern.Hits.Cast<Hit>().Count(h => h != Core.Hit.Off));
        app.Set(ParamId.Play, 0);
        Go(0.1);
        Assert.True(e.Groove.Step >= 0); // still sounding in the headphones
        Go(0.4);
        Assert.Equal(-1, e.Groove.Step);
    }

    [Fact]
    public void PicturesWaitForLateHeadphones()
    {
        long now = 0;
        var l = new Listening { Clock = () => now };
        var scope = new ScopeBuffer(l);
        for (int i = 0; i < 60_000; i++) scope.Write(i);
        l.Add(60_000);
        var got = new float[4];
        scope.Latest(got);
        Assert.Equal(59_999, got[3]);
        l.Report(10_000);
        scope.Latest(got);
        Assert.Equal(49_999, got[3]);
        l.Trim = 480;
        scope.Latest(got);
        Assert.Equal(49_519, got[3]);
        now += System.Diagnostics.Stopwatch.Frequency / 10; // a tenth of a second on, nothing new made
        Assert.InRange(l.Behind, 5_679, 5_681);
        l.Report(5_400); // a wobble moves it a little, other headphones at once
        Assert.InRange(l.Behind - l.Trim, 5_230, 5_270);
        l.Report(30_000);
        Assert.Equal(30_480, l.Behind);
        l.Reset();
        Assert.Equal(0, l.Behind);
    }

    [Fact]
    public void RandomChangesOneDrumOnly()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(new Patch());
        app.SetBars(4);
        app.NewBeat();
        var before = Enumerable.Range(0, Groove.RowCount).Select(app.EditPattern.DrumText).ToArray();
        for (int row = 0; row < Groove.RowCount; row++)
        {
            for (int i = 0; i < 12; i++) app.NewDrum(row);
            for (int d = 0; d < Groove.RowCount; d++) if (d > row) Assert.Equal(before[d], app.EditPattern.DrumText(d));
            Assert.Contains(app.EditPattern.DrumText(row), c => c is 'x' or 'X' or '?');
        }
        app.NewLines();
        for (int l = 0; l < 3; l++) Assert.Contains(Enumerable.Range(192, 64), t => !app.EditPattern.Ticks[l, t].IsRest);
        app.RollDrum(1, 9);
        Assert.Equal(2, app.HitsIn(1, 8)); app.RollDrum(1, 9); Assert.Equal(4, app.HitsIn(1, 8)); app.RollDrum(1, 9); Assert.Equal(1, app.HitsIn(1, 8));
    }

    // ---- Time signatures ------------------------------------------------------------------------------------

    private static int M(string name) => Meter.Find(name);

    [Theory]
    [InlineData("3/4", 1.2f)]
    [InlineData("7/8", 1.4f)]
    [InlineData("5/4", 2f)]
    [InlineData("Bar", 1.6f)]
    public void ADrumGoesRoundAtItsOwnLength(string meter, float seconds)
    {
        var p = Quiet();
        p.Groove[0].Drums[Groove.Rim, 0] = Core.Hit.On;
        p.Groove.SetMeter(Groove.Rim, M(meter));
        var x = Run(Warm(p), 6.3f);
        var hits = new List<float>();
        for (int i = 0; i < x.Length; i += 480)
            if (Peak(x.AsSpan(i, 480)) > 0.02f && (hits.Count == 0 || i / 48000f - hits[^1] > 0.5f)) hits.Add(i / 48000f);
        Assert.Equal((int)(6.25f / seconds) + 1, hits.Count);
        for (int i = 1; i < hits.Count; i++) Assert.InRange(hits[i] - hits[0], i * seconds - 0.03f, i * seconds + 0.03f);
    }

    [Fact]
    public void ALineRunsAgainstTheDrumsAndStartsAgainWithANewPattern()
    {
        var p = Quiet();
        p.Groove.SetMeter(Groove.LineTrack(1), M("3/4"));
        var e = Warm(p);
        Run(e, 1.65f); // just into the second bar
        Assert.InRange(e.Groove.TickOf(Groove.Kick), 0, 5);
        Assert.InRange(e.Groove.TickOf(Groove.LineTrack(1)), 16, 21);
        e.SetParam(ParamId.Pattern, 1);
        Run(e, 1.6f);
        Assert.Equal(1, e.Groove.PlayingPattern);
        Assert.InRange(e.Groove.TickOf(Groove.LineTrack(1)), 0, 6);
    }

    [Fact]
    public void SignaturesAreSavedAndLongBarsKeepTheirLastBeat()
    {
        var p = new Patch();
        p.Groove.SetMeter(Groove.Hat, M("5/4"));
        p.Groove.SetMeter(Groove.LineTrack(0), M("7/8"));
        p.Groove[2].SetBars(4);
        p.Groove[0].Hits[Groove.Hat, 76] = Core.Hit.Accent;
        p.Groove[2].Hits[Groove.Hat, 239] = Core.Hit.On;
        p.Groove[2].Ticks[0, 220] = new(40, Length: 4);
        foreach (var q in new[] { Patch.FromJson(p.ToJson()), p.Clone() })
        {
            Assert.Equal("5/4", q.Groove[1].MeterOf(Groove.Hat).Name);
            Assert.Equal(240, q.Groove[2].EndOf(Groove.Hat)); // three bars of 5/4 are the most that fit
            Assert.Equal(224, q.Groove[2].Span(0));
            Assert.Equal(Core.Hit.Accent, q.Groove[0].Hits[Groove.Hat, 76]);
            Assert.Equal(Core.Hit.On, q.Groove[2].Hits[Groove.Hat, 239]);
            Assert.Equal(40, q.Groove[2].Ticks[0, 220].Note);
            Assert.False(q.Groove[0].IsOwn(Groove.Kick));
        }
    }

    [Fact]
    public void TryingSignaturesLosesNothingAndUndoGoesBack()
    {
        var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(PresetStore.Factory.First(f => f.Name == "NIGHT TRAIN"));
        app.SetBars(2);
        string before = app.EditPattern.DrumText(Groove.Hat);
        foreach (string m in new[] { "2/4", "5/16", "7/4", "3/4" }) app.SetMeter(Groove.Hat, M(m));
        Assert.Equal(before[..12] + before[16..28], app.EditPattern.DrumText(Groove.Hat)); // each bar keeps its first three beats
        app.SetMeter(Groove.Hat, 0);
        Assert.Equal(before, app.EditPattern.DrumText(Groove.Hat));
        app.Undo();
        Assert.Equal("3/4", app.EditPattern.MeterOf(Groove.Hat).Name);
    }

    [Fact]
    public void TheWholeKitChangesAtOnceAndOneDrumCanStillDiffer()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(PresetStore.Factory.First(f => f.Name == "NIGHT TRAIN"));
        int[] kit = [.. Enumerable.Range(0, Groove.DrumCount)];
        string Text() => string.Join('|', kit.Select(app.EditPattern.DrumText));
        string before = Text();
        app.SetMeter(Groove.Ride, M("5/4"));
        app.SetMeters(kit, M("5/16"));
        app.SetMeters(kit, M("3/4"));
        Assert.All(kit, d => Assert.Equal(48, app.EditPattern.EndOf(d)));
        Assert.All(Enumerable.Range(Groove.DrumCount, Groove.TrackCount - Groove.DrumCount), t => Assert.False(app.EditPattern.IsOwn(t)));
        app.SetMeter(Groove.Hat, M("7/8"));
        Assert.Equal((56, 48), (app.EditPattern.EndOf(Groove.Hat), app.EditPattern.EndOf(Groove.Snare)));
        for (int i = 0; i < 3; i++) app.Undo();
        Assert.Equal((80, 64), (app.EditPattern.EndOf(Groove.Ride), app.EditPattern.EndOf(Groove.Snare)));
        app.Undo();
        Assert.Equal(before, Text());
    }

    [Fact]
    public void LongerPatternsAndClipsFollowTheInstrumentsBars()
    {
        var g = new Groove();
        g.SetMeter(Groove.Ride, M("3/4"));
        g.SetMeter(Groove.LineTrack(2), M("3/4"));
        var p = g[0];
        p.Drums[Groove.Ride, 0] = p.Drums[Groove.Kick, 0] = Core.Hit.On;
        p.SetBars(2);
        Assert.Equal("x...........x...........", p.DrumText(Groove.Ride));
        Assert.Equal(Core.Hit.On, p.Drums[Groove.Kick, 16]);
        int four = Array.FindIndex(ClipLibrary.All, c => c.Name == "1 6 3 7");
        ClipLibrary.Make(four, 2, 3, 9).PutInto(p, 2, 0);
        Assert.Equal(4, p.Bars);
        for (int bar = 0; bar < 4; bar++) Assert.False(p.Ticks[2, bar * 48].IsRest);
    }

    [Fact]
    public void EverySignatureHasItsPlaceAndIsKeptByName()
    {
        Assert.True(Meter.Every.Length < 256); // kept in a byte
        Assert.Equal(Meter.Every.Length, Meter.Every.Select(m => m.Name).Distinct().Count());
        Assert.All(Meter.Every, m => Assert.True(m.Bar % Groove.TicksPerStep == 0 && m.Bar is >= 12 and <= Groove.HomeTicks && m.Beat is >= 4 and <= 32, m.Name));
        Assert.Equal((104, 8), (Meter.Every[M("13/8")].Bar, Meter.Every[M("13/8")].Beat));
        Assert.Equal(M("13/8"), M(" 13 / 8"));
        foreach (string no in new[] { "", "4", "17/4", "0/4", "5/3", "-3/4", "2/16", "1/8", "65/16", "a/b" }) Assert.Equal(-1, M(no));
        for (int m = 1; m < Meter.Every.Length; m++)
        {
            var p = new Patch();
            p.Groove[1].SetBars(3);
            p.Groove.SetMeter(Groove.Rim, m);
            p.Groove[1].Hits[Groove.Rim, 4] = Core.Hit.On;
            var q = Patch.FromJson(p.ToJson());
            Assert.Equal(m, q.Groove.MeterOf(Groove.Rim));
            Assert.Equal(p.ToJson(), q.ToJson());
        }
    }

    [Theory]
    [InlineData("13/8", 26)] [InlineData("10/4", 40)] [InlineData("25/16", 25)]
    public void AnInstrumentGoesRoundInAnOwnSignature(string meter, int sixteenths)
    {
        var p = Quiet();
        p.Groove.SetMeter(Groove.Rim, M(meter));
        var e = Warm(p);
        int most = 0, rounds = 0, before = -1;
        for (int i = 0; i < 1200; i++) // twelve seconds
        {
            Run(e, 0.01f);
            int now = e.Groove.TickOf(Groove.Rim);
            if (now < before) rounds++;
            (before, most) = (now, Math.Max(most, now));
        }
        Assert.True(rounds >= 2);
        Assert.Equal(sixteenths * 4 - 1, most);
        Assert.Equal(sixteenths * 4, p.Groove[0].EndOf(Groove.Rim));
    }

    [Fact]
    public void RandomPartsFitEverySignature()
    {
        for (int m = 0; m < Meter.Every.Length; m++)
            for (int bars = 1; bars <= 4; bars *= 2)
            {
                var g = new Groove();
                g[0].SetBars(bars);
                for (int t = 0; t < Groove.TrackCount; t++) g.SetMeter(t, m);
                var r = new Random(m);
                for (int i = 0; i < 5; i++)
                {
                    GrooveMaker.Beat(r, g[0]);
                    for (int d = 0; d < Groove.RowCount; d++) GrooveMaker.Drum(r, g[0], d);
                    GrooveMaker.Lines(r, g[0], 3, 9);
                }
                for (int l = 0; l < 3; l++) Assert.Contains(Enumerable.Range(0, g[0].Span(l)), t => !g[0].Ticks[l, t].IsRest);
                for (int d = 0; d < Groove.RowCount; d++) for (int t = g[0].EndOf(d); t < g[0].Capacity; t++) Assert.Equal(Core.Hit.Off, g[0].Hits[d, t]);
            }
    }

    [Fact]
    public void RecordingLandsInTheInstrumentsOwnBar()
    {
        var p = Quiet();
        p.Groove.SetMeter(Groove.Rim, M("3/4"));
        p[ParamId.LiveRecord] = 1;
        var e = Warm(p);
        Run(e, 1.61f); // sixteen sixteenths: the fifth of its second time round
        e.Groove.Strike(Groove.Rim);
        Run(e, 0.05f);
        Assert.True(e.Groove.Recorded.TryDequeue(out var n));
        Assert.Equal(16, n.Tick);
    }
}
