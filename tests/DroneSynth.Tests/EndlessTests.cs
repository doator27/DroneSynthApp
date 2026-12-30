using DroneSynth.Core;
using Xunit;

namespace DroneSynth.Tests;

/// <summary>Music that makes itself up.</summary>
public sealed class EndlessTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-endless-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    /// <summary>Fast, so that a lot happens in little time.</summary>
    private static Patch Quick(int scale = 3, int root = 9, bool wander = false)
    {
        var p = new Patch();
        p[ParamId.Scale] = scale; p[ParamId.ScaleRoot] = root; p[ParamId.Tempo] = Params.Get(ParamId.Tempo).Max;
        p[ParamId.Endless] = p[ParamId.Play] = 1; p[ParamId.EndlessPace] = 1; p[ParamId.EndlessBusy] = 0.6f; p[ParamId.EndlessKey] = wander ? 1 : 0;
        return p;
    }

    /// <summary>Plays for a while and calls back at the start of each bar, once it is written.</summary>
    private static void Bars(SynthEngine e, int bars, Action<Pattern, int> bar)
    {
        var b = new float[960];
        for (int seen = -1, n = 0, i = 0; n < bars; i++)
        {
            Assert.True(i < 200_000);
            e.Process(b);
            Assert.All(b, x => Assert.True(float.IsFinite(x)));
            if (e.Groove.PlayingPattern >= 0 || e.Groove.Step < 0 || e.Groove.PatternBar == seen) continue;
            seen = e.Groove.PatternBar;
            bar(e.Groove.Current, seen * Groove.Ticks);
            n++;
        }
    }

    [Theory]
    [InlineData(3, 9)]
    [InlineData(6, 1)]
    [InlineData(20, 6)]
    [InlineData(39, 11)]
    public void EveryNoteIsInTheChosenKey(int scale, int root)
    {
        var e = new SynthEngine(scale);
        e.Load(Quick(scale, root));
        int notes = 0;
        Bars(e, 40, (p, from) =>
        {
            for (int t = from; t < from + Groove.Ticks; t++)
                for (int l = 0; l < Groove.LineCount; l++)
                    foreach (byte n in p.Ticks[l, t].All()) { notes++; Assert.Equal(n, Scales.SnapMidi(n, scale, root)); }
        });
        Assert.True(notes > 60, $"only {notes} notes");
        Assert.Equal((scale, root), (e.Endless.Scale, e.Endless.Root));
    }

    [Fact]
    public void ItChangesLittleByLittleAndDoesNotRepeat()
    {
        var e = new SynthEngine(5);
        e.Load(Quick());
        var bars = new List<string>();
        var sounds = new HashSet<string>();
        float biggest = 0;
        var before = new float[Endless.PartNames.Length];
        Bars(e, 100, (p, from) =>
        {
            bars.Add(string.Join(' ', Enumerable.Range(from, Groove.Ticks).Select(t => $"{p.Ticks[1, t].Note}{p.Ticks[2, t].Note}")));
            for (int i = 0; i < before.Length; i++)
            {
                if (e.Endless.SoundOf(i) is { } s) sounds.Add(i + s);
                biggest = Math.Max(biggest, Math.Abs(e.Endless.Presence(i) - before[i]));
                before[i] = e.Endless.Presence(i);
            }
        });
        Assert.True(bars.Distinct().Count() > 60, $"{bars.Distinct().Count()} different bars");
        Assert.True(sounds.Count > 12, $"{sounds.Count} sounds");
        Assert.InRange(biggest, 0.05f, 0.5f); // instruments fade, never jump
    }

    [Fact]
    public void WanderingVisitsOtherKeysAndNoKeyFindsItsOwn()
    {
        var e = new SynthEngine(3);
        e.Load(Quick(wander: true));
        var keys = new HashSet<string>();
        Bars(e, 120, (_, _) => keys.Add(e.Endless.KeyName));
        Assert.Contains("A Minor", keys);
        Assert.True(keys.Count >= 3, string.Join(", ", keys));

        e = new SynthEngine(3);
        e.Load(Quick(0));
        Bars(e, 2, (_, _) => { });
        Assert.True(e.Endless.Scale >= 2);
    }

    public static TheoryData<int> Moods => [.. Enumerable.Range(0, Mood.All.Length)];

    [Theory]
    [MemberData(nameof(Moods))]
    public void EveryMoodKeepsToItsOwnScalesOrTheChosenKey(int mood)
    {
        foreach (int chosen in new[] { 0, 3 })
        {
            int notes = 0;
            foreach (var b in Listen(0, 24, mood + 20, chosen, 9, mood: mood))
            {
                foreach (byte n in b.Lines.SelectMany(l => l).SelectMany(n => n.All())) { notes++; Assert.Equal(n, Scales.SnapMidi(n, b.Scale, b.Root)); }
                if (chosen == 0) Assert.Contains(b.Scale, Mood.All[mood].Scales);
                else Assert.Equal((3, 9), (b.Scale, b.Root));
            }
            Assert.True(notes > 8, $"{notes}");
        }
    }

    [Fact]
    public void MoodsDiffer()
    {
        (float Notes, float Hits, float Rise) Hear(string name)
        {
            int mood = Array.FindIndex(Mood.All, m => m.Name == name);
            var e = new SynthEngine(8);
            var p = Quick(0);
            p[ParamId.EndlessMood] = mood; p[ParamId.EndlessPace] = Mood.All[mood].Pace; p[ParamId.EndlessBusy] = Mood.All[mood].Notes; p[ParamId.EndlessDrums] = Mood.All[mood].Drums;
            e.Load(p);
            int notes = 0, hits = 0, up = 0, down = 0;
            Bars(e, 40, (q, from) =>
            {
                int last = 0;
                for (int t = from; t < from + Groove.Ticks; t++)
                {
                    for (int l = 0; l < Groove.LineCount; l++) if (!q.Ticks[l, t].IsRest) notes++;
                    for (int d = 0; d < Groove.DrumCount; d++) if (q.Hits[d, t] != Hit.Off) hits++;
                    if (q.Ticks[1, t].IsRest) continue;
                    int n = q.Ticks[1, t].Note;
                    if (last > 0 && n > last) up++; else if (last > 0 && n < last) down++;
                    last = n;
                }
            });
            return (notes / 40f, hits / 40f, up - down);
        }
        var (happy, sad, upbeat, triumph) = (Hear("Happy"), Hear("Sad"), Hear("Upbeat"), Hear("Triumphant"));
        Assert.True(upbeat.Notes > 3 * sad.Notes, $"{upbeat.Notes} {sad.Notes}");
        Assert.True(happy.Notes > 2 * sad.Notes);
        Assert.Equal(0, sad.Hits);
        Assert.True(upbeat.Hits > 10);
        Assert.True(triumph.Rise > 0 && sad.Rise < 0, $"{triumph.Rise} {sad.Rise}");
    }

    public static TheoryData<int> Genres => [.. Enumerable.Range(1, Genre.All.Length - 1)];

    [Theory]
    [MemberData(nameof(Genres))]
    public void EveryGenrePlaysItsRhythmInItsScales(int genre)
    {
        for (int way = 0; way < GenreStyle.Of[genre].Length; way++)
            for (int mood = 0; mood < Mood.All.Length; mood += mood < 2 ? 1 : 5)
            {
                var g = Genre.Of(genre, mood, way);
                string name = $"{g.Name} {GenreStyle.Of[genre][way].Name} {mood}";
                int bar = g.Steps * Groove.TicksPerStep;
                var notes = new int[Groove.LineCount];
                foreach (var b in Listen(genre, g.Form.Sum(f => f.Bars) + 1, genre + 5, way: way, mood: mood))
                {
                    Assert.Contains(b.Scale, g.Scales);
                    for (int l = 0; l < Groove.LineCount; l++)
                        for (int t = 0; t < Groove.Ticks; t++)
                            foreach (byte n in b.Lines[l][t].All())
                            {
                                notes[l]++;
                                Assert.True(t < bar && n is >= 24 and <= 100, $"{name}: {n} at {t}");
                                if (!g.Blue || l != 1) Assert.Equal(n, Scales.SnapMidi(n, b.Scale, b.Root));
                            }
                    string off = b.Off;
                    foreach (char part in "blc") if (off.Contains(part)) Assert.All(b.Lines["blc".IndexOf(part)], n => Assert.True(n.IsRest));
                    if (off.Contains('d')) { Assert.All(b.Drums, d => Assert.All(d, h => Assert.Equal(Hit.Off, h))); continue; }
                    foreach (var (row, steps) in g.Beat.Where(x => x.Row != Groove.Crash && !(x.Row == Groove.Kick && off.Contains('k'))))
                        for (int s = 0; s < g.Steps - (g.Fills ? 4 : 0); s++)
                            if (steps[(b.At * g.Steps + s) % steps.Length] == 'x') Assert.True(b.Drums[row][s * Groove.TicksPerStep] != Hit.Off, $"{name}: drum {row} at {s}");
                }
                for (int l = 0; l < Groove.LineCount; l++) Assert.True(g.Uses(l) == notes[l] > 0, $"{name}: line {l} has {notes[l]} notes");
            }
    }

    [Fact]
    public void EveryGenreSoundsAndStaysWithinBounds() => Parallel.ForEach(Enumerable.Range(1, Genre.All.Length - 1), new ParallelOptions { MaxDegreeOfParallelism = 3 }, genre =>
    {
        var e = new SynthEngine(genre);
        var p = Quick(0);
        var g = Genre.All[genre];
        p[ParamId.EndlessGenre] = genre; p[ParamId.EndlessPace] = g.Pace; p[ParamId.EndlessBusy] = g.Notes; p[ParamId.EndlessDrums] = 2; p[ParamId.EndlessStyle] = genre % GenreStyle.Of[genre].Length;
        e.Load(p);
        int bars = 0;
        Bars(e, 4, (_, _) => bars++);
        Assert.Equal(4, bars);
    });

    [Fact]
    public void GenresAreWrittenOutProperly()
    {
        Assert.Equal(Genre.All.Length, Genre.All.Select(g => g.Name).Distinct().Count());
        Assert.Equal(Mood.All.Length, Mood.All.Select(g => g.Name).Distinct().Count());
        Assert.All(GenreStyle.Of, w => Assert.True(w.Length is >= 3 and <= GenreStyle.Most && w.Select(x => x.Name).Distinct().Count() == w.Length));
        for (int mood = 0; mood < Mood.All.Length; mood++) for (int way = 0; way < GenreStyle.Of[0].Length; way++) Assert.Equal(6, Endless.SoundsFor(Genre.Of(0, mood, way)).Length);
        foreach (var g in Enumerable.Range(1, Genre.All.Length - 1).SelectMany(i => GenreStyle.Of[i].Select((_, way) => Genre.Of(i, 0, way))))
        {
            Assert.All(Endless.SoundsFor(g), Assert.NotEmpty); // and every name is a sound there is
            Assert.True(g.Fills == false || g.Steps == 16, g.Name);
            Assert.All(g.Beat, b => Assert.True(b.Steps.Length % g.Steps == 0 && b.Steps.Length <= 64 && b.Steps.All("x.o".Contains), $"{g.Name} {b.Row}"));
            Assert.Equal(g.Beat.Length, g.Beat.Select(b => b.Row).Distinct().Count());
            Assert.All(g.Strum.Concat(g.Pulse), s => Assert.InRange(s, 0, g.Steps - 1));
            Assert.NotEmpty(g.Form);
            Assert.All(g.Form, f => Assert.True(f.Bars % 4 == 0 && f.Name.Length > 0 && f.Off.All("blcdk".Contains) && f.Rest.Contains('x') && (f.Chords ?? [0]).All(c => c is >= 0 and < 7), $"{g.Name} {f.Name}"));
            Assert.InRange(g.Bpm, 40, 200);
        }
    }

    private sealed record Heard(string Off, string Section, int At, int Degree, int Scale, int Root, NoteStep[][] Lines, Hit[][] Drums)
    {
        /// <summary>The notes of a line with their places in sixteenths.</summary>
        public (int Step, int Note)[] Notes(int line) => [.. Lines[line].Select((n, t) => (t / Groove.TicksPerStep, (int)n.Note)).Where(n => n.Item2 > 0)];
        public int Hits(int drum) => Drums[drum].Count(h => h != Hit.Off);
        /// <summary>How far a note is above the home note, within an octave.</summary>
        public int Above(int note) => ((note - Root) % 12 + 12) % 12;
    }

    private static List<Heard> Listen(string genre, int bars, int seed = 1, int scale = 0, int root = 0) => Listen(Array.FindIndex(Genre.All, g => g.Name == genre), bars, seed, scale, root);
    private static List<Heard> Listen(int genre, int bars, int seed = 1, int scale = 0, int root = 0, int way = 0, int mood = 0)
    {
        var g = Genre.Of(genre, mood, way);
        var e = new Endless(seed); // on its own, without making the sound
        var p = Quick(scale, root);
        (p[ParamId.EndlessGenre], p[ParamId.EndlessStyle], p[ParamId.EndlessMood]) = (genre, way, mood);
        p[ParamId.EndlessPace] = g.Pace; p[ParamId.EndlessBusy] = g.Notes; p[ParamId.EndlessDrums] = 2;
        var heard = new List<Heard>();
        for (int bar = 0; bar < bars; bar++)
        {
            var values = p.Values.ToArray();
            e.Apply(values, 1.2f);
            int from = e.NextBar(values) * Groove.Ticks;
            var q = e.Pattern;
            heard.Add(new(e.Off, e.SectionName, e.SectionBar, e.Degree, e.Scale, e.Root,
            [.. Enumerable.Range(0, Groove.LineCount).Select(l => Enumerable.Range(from, Groove.Ticks).Select(t => q.Ticks[l, t]).ToArray())],
            [.. Enumerable.Range(0, Groove.DrumCount).Select(d => Enumerable.Range(from, Groove.Ticks).Select(t => q.Hits[d, t]).ToArray())]));
        }
        return heard;
    }

    [Fact]
    public void BluesHasTwelveBarsAndAnswersItself()
    {
        var bars = Listen("Blues", 25);
        Assert.Equal([0, 0, 0, 0, 3, 3, 0, 0, 4, 3, 0, 4, 0, 0, 0, 0, 3, 3, 0, 0, 4, 3, 0, 4, 0], bars.Select(b => b.Degree));
        foreach (int quiet in new[] { 2, 3, 6, 7, 11 }) Assert.Empty(bars[quiet].Notes(1));
        Assert.All(new[] { 0, 4, 8 }, b => Assert.NotEmpty(bars[b].Notes(1)));
        Assert.Contains(Enumerable.Range(1, 6).SelectMany(seed => Listen("Blues", 24, seed)), b => b.Notes(1).Any(n => b.Above(n.Note) == 3)); // blue notes
        Assert.All(Listen("Blues", 36, 2, 12, 4), b => Assert.All(b.Notes(1), n => Assert.Equal(n.Note, Scales.SnapMidi(n.Note, 12, 4)))); // not in a key you chose
    }

    [Theory]
    [InlineData("Irish jig")]
    [InlineData("Irish reel")]
    [InlineData("Klezmer")]
    public void DanceTunesRepeatTheirPartsAndEndAtHome(string genre)
    {
        var bars = Listen(genre, 32);
        Assert.Equal(["First part", "First part again", "Second part", "Second part again"], bars.Select(b => b.Section).Distinct());
        double Alike(int a, int b) => Enumerable.Range(0, 8).Average(i => (double)bars[a + i].Notes(1).Intersect(bars[b + i].Notes(1)).Count() / Math.Max(1, bars[a + i].Notes(1).Length));
        Assert.True(Alike(0, 8) > 0.6 && Alike(16, 24) > 0.6, $"{Alike(0, 8)} {Alike(16, 24)}");
        Assert.True(Alike(0, 16) < 0.5);
        Assert.True(bars.Skip(16).SelectMany(b => b.Notes(1)).Average(n => n.Note) > bars.Take(16).SelectMany(b => b.Notes(1)).Average(n => n.Note) + 2); // the second part is higher
        foreach (int end in new[] { 7, 15, 23, 31 }) if (bars[end].Notes(1) is { Length: > 0 } last && last[^1].Step >= (genre == "Irish jig" ? 6 : 8)) Assert.Equal(0, bars[end].Above(last[^1].Note));
    }

    [Fact]
    public void ARagaOpensSlowlyAndKeepsItsWayUp()
    {
        int alap = 0, gat = 0;
        for (int seed = 0; seed < 8; seed++)
        {
            var bars = Listen("Hindustani", 34, seed);
            Assert.All(bars.Take(16), b => Assert.All(b.Drums, d => Assert.All(d, h => Assert.Equal(Hit.Off, h))));
            Assert.True(bars[16].Hits(Groove.LowTom) == 8 && bars[17].Hits(Groove.LowTom) == 4); // the second half of the cycle opens up
            alap += bars.Take(8).Sum(b => b.Notes(1).Length);
            gat += bars.Skip(16).Take(8).Sum(b => b.Notes(1).Length);
            Assert.Equal([0, 2, 4, 6, 8, 10, 12, 14], bars[31].Notes(1).Select(n => n.Step)); // the tihai
            Assert.Equal((0, 0), (bars[32].Notes(1)[0].Step, bars[32].Above(bars[32].Notes(1)[0].Note))); // and where it lands
            if (Raga.Of[bars[0].Scale] is not { NotUp.Length: > 0 } raga) continue;
            var notes = Scales.All[bars[0].Scale].Notes;
            foreach (var b in bars.Skip(1).Take(29))
                foreach (var (a, c) in b.Notes(1).Zip(b.Notes(1).Skip(1)))
                    if (c.Note > a.Note && c.Note - a.Note < 5) Assert.DoesNotContain(Array.IndexOf(notes, b.Above(c.Note)), raga.NotUp);
        }
        Assert.True(alap * 1.5 < gat, $"{alap} {gat}");
    }

    [Fact]
    public void GamelanWeavesAroundOneCoreMelody()
    {
        foreach (var b in Listen("Gamelan", 24))
        {
            var core = b.Notes(0);
            Assert.Equal([0, 4, 8, 12], core.Select(n => n.Step));
            foreach (var (step, note) in core)
                for (int l = 1; l < 3; l++) Assert.Equal(note % 12, b.Notes(l).First(n => n.Step == step).Note % 12);
            Assert.Equal(b.At % 4 == 0 ? 1 : 0, b.Hits(Groove.LowTom)); // the gong closes the cycle
            if (b.At % 4 == 0) Assert.Equal(0, b.Above(core[0].Note));
        }
    }

    [Fact]
    public void SalsaBassGetsToTheNextChordEarly()
    {
        var bars = Listen("Salsa", 24);
        foreach (var (now, next) in bars.Zip(bars.Skip(1)))
            Assert.Equal((next.Root + Scales.All[next.Scale].Notes[next.Degree]) % 12, now.Notes(0).Single(n => n.Step == 12).Note % 12);
    }

    [Fact]
    public void JazzBassWalksIntoEachChord()
    {
        foreach (var (now, next) in Listen("Jazz", 64) is var bars ? bars.Zip(bars.Skip(1)) : [])
        {
            Assert.Equal([0, 4, 8, 12], now.Notes(0).Select(n => n.Step));
            int gap = Math.Abs(now.Notes(0)[^1].Note - next.Notes(0)[0].Note) % 12;
            Assert.InRange(Math.Min(gap, 12 - gap), 1, 3);
        }
    }

    [Fact]
    public void DanceMusicBreaksDownBuildsAndDrops()
    {
        var bars = Listen("House", 32);
        Assert.All(bars.Where(b => b.Section is "Breakdown" or "Build"), b => Assert.Equal(0, b.Hits(Groove.Kick)));
        Assert.Equal([4, 4, 8, 16], bars.Where(b => b.Section == "Build").Select(b => b.Hits(Groove.Snare)));
        Assert.True(bars.Last().Section == "Drop" && bars.Last().Hits(Groove.Kick) == 4);
    }

    [Fact]
    public void EveryGenreKeepsToAnyKeyYouChoose() => Parallel.ForEach(Enumerable.Range(1, Genre.All.Length - 1), new ParallelOptions { MaxDegreeOfParallelism = 3 }, genre =>
    {
        foreach (int scale in new[] { 6, 7, 16, 28 }) // five, two, eight and six notes
            Assert.All(Listen(Genre.All[genre].Name, 20, genre, scale, 5), b => Assert.All(b.Lines.SelectMany(l => l).SelectMany(n => n.All()), n => Assert.Equal(n, Scales.SnapMidi(n, scale, 5))));
    });

    [Fact]
    public void AGenreCanBeSwappedWhilePlayingAndLeftAgain()
    {
        var e = new SynthEngine(4);
        e.Load(Quick(0));
        Bars(e, 2, (_, _) => { });
        foreach (string name in new[] { "Irish jig", "Gabber", "Hindustani", "Ambient" })
        {
            int g = Array.FindIndex(Genre.All, x => x.Name == name);
            e.SetParam(ParamId.EndlessGenre, g);
            Bars(e, 3, (_, _) => { });
            Assert.Contains(e.Endless.Scale, Genre.All[g].Scales);
            int bar = 0;
            Bars(e, 1, (q, from) => { for (int t = from; t < from + Groove.Ticks; t++) for (int d = 0; d < Groove.DrumCount; d++) if (q.Hits[d, t] != Hit.Off) bar = Math.Max(bar, t - from); });
            Assert.True(bar < Genre.All[g].Steps * Groove.TicksPerStep);
        }
    }

    [Fact]
    public void AGenreBringsItsTempoAndAmbientGivesYoursBack()
    {
        using var app = new Controller(new SynthEngine(2), new PresetStore(_dir));
        float tempo = app.Get(ParamId.Tempo);
        app.Set(ParamId.Endless, 1);
        app.Set(ParamId.EndlessGenre, 12);
        Assert.Equal(Genre.All[12].Bpm, Params.Bpm(app.Get(ParamId.Tempo)));
        app.Set(ParamId.EndlessMood, 2);
        Assert.True(Params.Bpm(app.Get(ParamId.Tempo)) < Genre.All[12].Bpm);
        app.Set(ParamId.EndlessMood, 0);
        app.Set(ParamId.EndlessGenre, 0);
        Assert.Equal(tempo, app.Get(ParamId.Tempo));
    }

    [Fact]
    public void AMoodBringsItsTempoAndGivesYoursBack()
    {
        using var app = new Controller(new SynthEngine(2), new PresetStore(_dir));
        app.Set(ParamId.Scale, 0);
        float tempo = app.Get(ParamId.Tempo);
        app.Set(ParamId.EndlessMood, 3);
        Assert.Equal(tempo, app.Get(ParamId.Tempo));
        app.Set(ParamId.Endless, 1);
        Assert.Equal(Mood.All[3].Bpm, Params.Bpm(app.Get(ParamId.Tempo)));
        app.Set(ParamId.EndlessMood, 2);
        Assert.Equal(Mood.All[2].Bpm, Params.Bpm(app.Get(ParamId.Tempo)));
        app.Set(ParamId.Play, 0);
        Assert.Equal(tempo, app.Get(ParamId.Tempo));
    }

    [Fact]
    public void AnotherMoodIsTakenUpAtTheNextBar()
    {
        var e = new SynthEngine(3);
        var p = Quick(0);
        p[ParamId.EndlessMood] = 1;
        e.Load(p);
        Bars(e, 3, (_, _) => { });
        int root = e.Endless.Root;
        e.SetParam(ParamId.EndlessMood, 2);
        Bars(e, 2, (_, _) => { });
        Assert.Contains(e.Endless.Scale, Mood.All[2].Scales);
        Assert.Equal(root, e.Endless.Root);
    }

    [Fact]
    public void ANewKeyIsTakenUpAtTheNextBar()
    {
        var e = new SynthEngine(3);
        var p = Quick();
        p[ParamId.EndlessPace] = 0;
        e.Load(p);
        Bars(e, 3, (_, _) => { });
        e.SetParam(ParamId.ScaleRoot, 2);
        bool chord = false;
        Bars(e, 2, (q, from) => chord = q.Ticks[2, from].IsChord);
        Assert.True(chord);
        Assert.Equal("D Minor", e.Endless.KeyName);
    }

    [Fact]
    public void ItStaysAtAPleasantLevelOverAnySound()
    {
        Parallel.ForEach(PresetStore.Factory, preset =>
        {
            var e = new SynthEngine(7);
            var p = preset.Clone();
            p[ParamId.Endless] = p[ParamId.Play] = 1;
            e.Load(p);
            var b = new float[96000];
            for (int s = 0; s < 24; s++)
            {
                e.Process(b);
                float rms = MathF.Sqrt(b.Average(x => x * x)), peak = b.Max(MathF.Abs);
                if (s < 3) continue;
                Assert.True(rms > 0.004f, $"{preset.Name} is silent at {s} s: {rms}");
                Assert.True(rms < 0.6f, $"{preset.Name} is too loud at {s} s: {rms}");
            }
        });
    }

    [Fact]
    public void TheUsersMusicIsLeftAloneAndComesBack()
    {
        using var app = new Controller(new SynthEngine(2), new PresetStore(_dir));
        app.Load(PresetStore.Factory.First(f => f.Name == "NIGHT TRAIN"));
        app.Set(ParamId.Play, 1);
        string before = app.Patch.ToJson();
        app.Set(ParamId.Endless, 1);
        var b = new float[96000];
        for (int i = 0; i < 12; i++) { app.Engine.Process(b); app.Update(); }
        Assert.Equal(-1, app.Engine.Groove.PlayingPattern);
        app.Set(ParamId.Endless, 0);
        Assert.Equal(1, app.Get(ParamId.Play)); // it was playing before
        Assert.Equal(before, app.Patch.ToJson());
        for (int i = 0; i < 4; i++) app.Engine.Process(b);
        Assert.True(app.Engine.Groove.PlayingPattern >= 0);

        app.Set(ParamId.Endless, 1);
        app.Load(PresetStore.Factory[0]); // another sound under the same music
        Assert.Equal((1f, 1f), (app.Get(ParamId.Endless), app.Get(ParamId.Play)));
        app.Set(ParamId.Play, 0);
        Assert.Equal(0, app.Get(ParamId.Endless));
    }
}
