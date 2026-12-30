using DroneSynth.Core;
using Xunit;

namespace DroneSynth.Tests;

public sealed class ScaleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-scales-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void EveryScaleIsWellFormedAndDifferent()
    {
        Assert.Equal(["OFF", "CHROM", "MAJOR", "MINOR", "DORIA", "PENT+", "PENT-", "5THS"], Scales.Names[..8]); // presets rely on the order
        Assert.Equal(Scales.All.Length, Scales.Names.Distinct().Count());
        foreach (var s in Scales.All.Skip(1))
        {
            Assert.Equal(0, s.Notes[0]);
            Assert.Equal(s.Notes.Distinct().Order(), s.Notes);
            Assert.True(s.Notes[^1] < 12 && s.Code.Length <= 5 && s.From.Length > 0, s.Name);
            if (s.Cents is not null) Assert.Equal(s.Notes.Length, s.Cents.Length);
        }
        Assert.Equal(Scales.All.Length - 1, Scales.All.Skip(1).Select(s => string.Join(',', s.Notes) + "/" + string.Join(',', s.Cents ?? [])).Distinct().Count());
    }

    [Fact]
    public void PlayedNotesUseTheScalesOwnTuning()
    {
        float Hz(int scale, int root, int note, bool locked = true)
        {
            var p = new Patch();
            p[ParamId.Volume1] = p[ParamId.Volume2] = p[ParamId.LineEcho2] = p[ParamId.LineReverb2] = p[ParamId.LineReso2] = 0;
            p[ParamId.LineWave2] = 0.5f; p[ParamId.LineCutoff2] = 0.9f; p[ParamId.Scale] = scale; p[ParamId.ScaleRoot] = root; p[ParamId.KeyLock] = locked ? 0 : 1;
            var e = new SynthEngine();
            e.Load(p);
            e.Groove.Key(1, note, true);
            var b = new float[SynthEngine.SampleRate * 4];
            e.Process(b);
            var x = b.Where((_, i) => i % 2 == 0).Skip(SynthEngine.SampleRate).ToArray();
            return Enumerable.Range(1, x.Length - 1).Count(i => x[i - 1] < 0 && x[i] >= 0) * (float)SynthEngine.SampleRate / x.Length;
        }
        int rast = Array.IndexOf(Scales.Names, "RAST");
        Assert.InRange(Hz(rast, 0, 76), 638.5f, 642.5f); // half way between D#5 and E5
        Assert.InRange(Hz(rast, 2, 78), 717, 721);       // the same step from D: F# half flat
        Assert.InRange(Hz(rast, 0, 79), 782, 786);       // G as on a piano
        Assert.InRange(Hz(2, 0, 73), 521, 525);          // C# in C major goes to C
        Assert.InRange(Hz(2, 0, 73, false), 552, 557);   // and stays C# when any note goes
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void ARandomLineLeavesTheOthersAloneAndStaysInKey(int line)
    {
        var r = new Random(9);
        for (int scale = 2; scale < Scales.All.Length; scale++)
            for (int root = 0; root < 12; root++)
            {
                var p = new Pattern().Line(0, "36 - 40").Line(1, "60 - 64").Line(2, "48 - 52");
                var before = Enumerable.Range(0, 3).Select(p.LineText).ToArray();
                GrooveMaker.Line(r, p, line, scale, root);
                for (int l = 0; l < 3; l++) if (l != line) Assert.Equal(before[l], p.LineText(l));
                var notes = Enumerable.Range(0, 16).Select(i => p.Notes[line, i]).Where(n => !n.IsRest).ToList();
                Assert.NotEmpty(notes);
                Assert.All(notes, n => Assert.Equal(n.Note, Scales.SnapMidi(n.Note, scale, root)));
            }
    }

    [Fact]
    public void RandomLinesGoTogether()
    {
        int kicks = 0, met = 0, back = 0, onBeat = 0, agree = 0, moves = 0, small = 0, tries = 0;
        foreach (int scale in new[] { 2, 3, 4, 8, 12 })
            for (int seed = 0; seed < 60; seed++, tries++)
            {
                var r = new Random(seed);
                var p = new Pattern();
                p.SetBars(4);
                GrooveMaker.Beat(r, p);
                GrooveMaker.Lines(r, p, scale, 0);
                if (seed % 3 > 0) GrooveMaker.Line(r, p, seed % 3 - 1, scale, 0); // a new bass or lead goes with what is there
                int chord = 0;
                string Rhythm(int bar) => string.Concat(Enumerable.Range(bar * 16, 16).Select(i => p.Notes[1, i].IsRest ? '.' : 'x'));
                if (Rhythm(0) == Rhythm(1) || Rhythm(0) == Rhythm(2)) back++;
                int before = -1;
                for (int i = 0; i < 64; i++)
                {
                    if (!p.Notes[2, i].IsRest) chord = p.Notes[2, i].Note;
                    int Above(int note) => ((note - chord) % 12 + 12) % 12;
                    if (i % 16 == 0) Assert.Equal(0, Above(p.Notes[0, i].Note)); // the bass has the root when a bar begins
                    if (p.Drums[Groove.Kick, i] != Hit.Off) { kicks++; if (!p.Notes[0, i].IsRest) met++; }
                    if (p.Notes[1, i] is not { IsRest: false } n) continue;
                    if (i % 4 == 0) { onBeat++; if (Above(n.Note) is 0 or 3 or 4 or 5 or 6 or 7 or 8) agree++; }
                    if (before > 0) { moves++; if (Math.Abs(n.Note - before) <= 5) small++; }
                    before = n.Note;
                }
                Assert.Equal(0, (p.Notes[2, 0].Note) % 12); // begins at home
            }
        Assert.True(met >= kicks * 0.99, $"{met} of {kicks} kicks have a bass note");
        Assert.Equal(tries, back);
        Assert.Equal(onBeat, agree);
        Assert.True(small >= moves * 0.8, $"{small} of {moves} steps in the melody are small");
    }

    private static int Name(PartStyle[] of, string name) => Array.FindIndex(of, s => s.Name == name) is >= 0 and var i ? i : throw new ArgumentException(name);

    [Fact]
    public void EveryStyleWritesInKeyInEverySignature()
    {
        foreach (int scale in new[] { 0, 2, 4, 9, 14 })
            foreach (int meter in new[] { "4/4", "3/4", "7/8", "5/16", "15/16", "13/8", "3/16", "3/2", "16/4", "25/16" }.Select(Meter.Find))
                for (int style = 0; style < 12; style++)
                {
                    var g = new Groove();
                    for (int t = 0; t < Groove.TrackCount; t++) g.SetMeter(t, meter);
                    var p = g[0];
                    p.SetBars(style % 2 == 0 ? 1 : 4);
                    var r = new Random(style);
                    GrooveMaker.Beat(r, p, style);
                    Assert.True(Enumerable.Range(0, Groove.DrumCount).Any(d => Enumerable.Range(0, p.EndOf(d)).Any(t => p.HitAt(d, t) != Hit.Off)), PartStyle.Beat[style].Name);
                    GrooveMaker.Lines(r, p, scale, 7, false, [style % PartStyle.Bass.Length, style % PartStyle.Lead.Length, style % PartStyle.Chords.Length]);
                    for (int l = 0; l < 3; l++)
                    {
                        var notes = Enumerable.Range(0, p.EndOf(Groove.LineTrack(l))).Select(t => p.NoteAt(l, t)).Where(n => !n.IsRest).ToArray();
                        Assert.True(notes.Length > 0, $"{PartStyle.For(l)[style % PartStyle.For(l).Length].Name} is empty in {Meter.Every[meter].Name}");
                        if (scale > 0) Assert.All(notes, n => Assert.Equal(n.Note, Scales.SnapMidi(n.Note, scale, 7)));
                    }
                }
    }

    [Fact]
    public void StylesDoWhatTheySay()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            Pattern Made(int line, string name)
            {
                var r = new Random(seed);
                var p = new Pattern();
                p.SetBars(4);
                GrooveMaker.Beat(r, p, 1);
                GrooveMaker.Line(r, p, 2, 2, 0);
                GrooveMaker.Line(r, p, line, 2, 0, false, Name(PartStyle.For(line), name));
                return p;
            }
            static int[] Places(Pattern p, int line) => [.. Enumerable.Range(0, 64).Where(i => !p.Notes[line, i].IsRest)];
            int[] beats = [.. Enumerable.Range(0, 16).Select(i => i * 4)];

            var walk = Made(0, "Walking");
            Assert.True(beats.All(Places(walk, 0).Contains));
            var steps = Places(walk, 0).Select(i => (int)walk.Notes[0, i].Note).ToArray();
            Assert.True(steps.Zip(steps.Skip(1)).Count(s => Math.Abs(s.First - s.Second) is > 0 and <= 5) >= steps.Length * 0.6, string.Join(' ', steps));
            Assert.True(steps.Zip(steps.Skip(1)).Count(s => s.First == s.Second) <= 1, string.Join(' ', steps));
            Assert.All(steps, n => Assert.InRange(n, 28, 52));

            var roots = Made(0, "Root notes");
            int chord = 0;
            for (int i = 0; i < 64; i++)
            {
                if (!roots.Notes[2, i].IsRest) chord = roots.Notes[2, i].Note % 12;
                if (!roots.Notes[0, i].IsRest) Assert.Equal(chord, roots.Notes[0, i].Note % 12);
            }
            Assert.True(beats.All(Places(roots, 0).Contains));

            var pedal = Made(0, "Pedal");
            Assert.All(Places(pedal, 0), i => Assert.Equal(0, pedal.Notes[0, i].Note % 12));
            Assert.All(Places(Made(2, "Offbeats"), 2), i => Assert.Equal(2, i % 4));
            var riff = Made(1, "Riff");
            var shape = Places(riff, 1).GroupBy(i => i / 16).Select(b => string.Join(',', b.Select(i => i % 16))).Distinct();
            Assert.Single(shape);
            Assert.True(Places(Made(1, "Sparse"), 1).Length <= 12);
            Assert.True(Places(Made(1, "Fast runs"), 1).Length >= 20);

            Assert.All(Places(Made(0, "Between the beats"), 0), i => Assert.Equal(2, i % 4));
            Assert.All(Places(Made(0, "Rolling"), 0), i => Assert.NotEqual(0, i % 4));
            Assert.Equal(64, Places(Made(0, "Sixteenths"), 0).Length);
            var tumbao = Made(0, "Tumbao");
            for (int bar = 0; bar < 3; bar++) if (!tumbao.Notes[0, bar * 16 + 12].IsRest) Assert.Equal(tumbao.Notes[0, bar * 16 + 16].Note % 12, tumbao.Notes[0, bar * 16 + 12].Note % 12);
            Assert.All(Places(Made(2, "Oom-pah"), 2), i => Assert.True(i % 4 == 0 && i % 16 != 0));
            Assert.Equal([4, 12, 20, 28, 36, 44, 52, 60], Places(Made(2, "Backbeat"), 2));
            Assert.Equal([14, 30, 46, 62], Places(Made(2, "Last beat"), 2));
            int Moves(string name, int way) { var p = Made(1, name); var n = Places(p, 1); return n.Zip(n.Skip(1)).Where(x => x.First / 16 == x.Second / 16).Count(x => Math.Sign(p.Notes[1, x.Second].Note - p.Notes[1, x.First].Note) == way); }
            Assert.True(Moves("Falling", -1) > 3 * Moves("Falling", 1) && Moves("Rising", 1) > 3 * Moves("Rising", -1));
            var jumps = Made(1, "Octave jumps");
            Assert.True(Places(jumps, 1).Chunk(2).Count(c => c.Length == 2 && jumps.Notes[1, c[1]].Note - jumps.Notes[1, c[0]].Note == 12) > 12);
            var over = Made(1, "Over a drone");
            Assert.True(Places(over, 1).Count(i => over.Notes[1, i].Note % 12 == 0) >= 16);
        }
    }

    [Fact]
    public void AStyleIsRemembered()
    {
        string dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            int walking = Name(PartStyle.Bass, "Walking"), rock = Name(PartStyle.Beat, "Rock");
            using (var app = new Controller(new SynthEngine(), new PresetStore(dir))) { app.SetStyle(0, walking); app.SetStyle(-1, rock); app.NewBeat(); app.NewLines(); }
            using var again = new Controller(new SynthEngine(), new PresetStore(dir));
            Assert.Equal((walking, 0, rock), (again.StyleOf(0), again.StyleOf(1), again.StyleOf(-1)));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ChordsForAMelodySuitIt()
    {
        int suits = 0, all = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var p = new Pattern();
            p.SetBars(4);
            p.Line(1, "60 - - - 64 - - - 67 - - - 64 - - - 65 - - - 69 - - - 72 - - - 69 - - - 67 - - - 71 - - - 74 - - - 71 - - - 60 - - - 64 - - - 67 - - - 64 - - -"); // C F G C
            GrooveMaker.Line(new Random(seed), p, 2, 2, 0);
            for (int bar = 0; bar < 4; bar++, all++) if (p.Notes[2, bar * 16].Note % 12 == new[] { 0, 5, 7, 0 }[bar]) suits++;
        }
        Assert.True(suits > all * 0.6, $"{suits} of {all}");
    }

    [Fact]
    public void RandomLinesMayLeaveTheKeyOnlyWhenAllowed()
    {
        var p = new Pattern();
        int outside = 0;
        for (int i = 0; i < 20; i++)
        {
            GrooveMaker.Lines(new Random(i), p, 2, 0, true);
            foreach (var n in p.Notes) if (!n.IsRest && Scales.SnapMidi(n.Note, 2, 0) != n.Note) outside++;
        }
        Assert.True(outside > 20);
    }

    [Fact]
    public void TheSwitchRemembersTheKeyAndChoosingAScaleTurnsItOn()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(new Patch());
        app.ToggleKeyLock();
        Assert.Equal(3, app.ActiveScale); // no scale yet: minor
        app.Set(ParamId.Scale, 19); app.Set(ParamId.ScaleRoot, 9);
        Assert.Equal("A Hijaz", app.KeyName);
        app.ToggleKeyLock();
        Assert.Equal((0, 61), (app.ActiveScale, app.InKey(61)));
        app.Set(ParamId.Scale, 20);
        Assert.Equal(20, app.ActiveScale);
        app.Undo();
        Assert.Equal((0, 19), (app.ActiveScale, (int)app.Get(ParamId.Scale)));
        for (int i = 0; i < 40; i++)
        {
            app.Set(ParamId.Scale, 19); app.Set(ParamId.KeyLock, 0);
            app.NewSteps();
            Assert.All(Enumerable.Range(0, 8), s => Assert.Equal(0, Scales.SnapMidi(60 + (int)app.Get(ParamId.Step1 + s) - 12, 19, 0) - (60 + (int)app.Get(ParamId.Step1 + s) - 12)));
        }
    }

    [Fact]
    public void PresetsKeepTheSwitchAndOldOnesStayLocked()
    {
        var p = new Patch();
        p[ParamId.Scale] = 30; p[ParamId.KeyLock] = 1;
        Assert.Equal(p.Values, Patch.FromJson(p.ToJson()).Values);
        Assert.Equal(3, Scales.Active(Patch.FromJson("""{"Values":{"Scale":3}}""").Values));
    }
}
