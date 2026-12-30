using System.Net;
using System.Security.Cryptography;
using DroneSynth.Core;
using DroneSynth.Phone;
using SkiaSharp;
using Xunit;

namespace DroneSynth.Tests;

// The current theme is shared, so classes that open the interface take turns.
[Collection("Interface")]
public sealed class PhoneTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-phone-" + Guid.NewGuid().ToString("N"));
    private readonly Controller _app;
    private readonly PhoneApp _ui;
    private readonly SKSurface _surface = SKSurface.Create(new SKImageInfo(1000, 1000));
    private float _w = 411, _h = 914;
    private long _now = 10_000;
    private string? _typed;

    private sealed class Host(PhoneTests t) : IPhoneHost
    {
        public string AudioStatus => "48 kHz";
        public bool? Wireless => t._wireless;
        public void AskText(string title, string text, Action<string> done, TypedText kind = TypedText.Words) { if (t._typed is not null) done(t._typed); }
    }

    public PhoneTests()
    {
        _app = new Controller(new SynthEngine(), new PresetStore(_dir));
        _app.Settings.CheckForUpdates = false;
        _app.Load(new Patch());
        _ui = new PhoneApp(_app, new Host(this), new Updates(new HttpClient(), "1.0.0", _dir, _ => { }));
        _ui.Touch.Clock = () => _now;
    }
    public void Dispose() { _app.Dispose(); _surface.Dispose(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private void Frame() => _ui.Draw(_surface.Canvas, _w, _h, default);
    private void Go(int section, int tab) { _ui.Show(section, tab); Frame(); }
    private SKRect Area(string id) => _ui.Touch.Zones.Last(z => z.Id == id).Area;
    private static SKPoint Mid(SKRect r) => new(r.MidX, r.MidY);
    private void Tap(SKPoint p) { _now += 1000; _ui.Touch.Down(0, p); _ui.Touch.Up(0, p); Frame(); }
    private void Tap(string id) => Tap(Mid(Area(id)));
    private void Drag(int finger, SKPoint from, SKPoint to, int parts = 10, bool release = true)
    {
        _now += 1000;
        _ui.Touch.Down(finger, from);
        for (int i = 1; i <= parts; i++) { _ui.Touch.Move(finger, new(from.X + (to.X - from.X) * i / parts, from.Y + (to.Y - from.Y) * i / parts)); Frame(); }
        if (release) { _ui.Touch.Up(finger, to); Frame(); }
    }

    private static IEnumerable<(int, int)> Pages => from s in Enumerable.Range(0, PhoneApp.SectionCount) from t in Enumerable.Range(0, PhoneApp.TabCount(s)) select (s, t);

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(914, 411)] [InlineData(640, 360)] [InlineData(800, 1280)]
    public void EveryControlCanBeReachedAndFitsTheScreen(float w, float h)
    {
        (_w, _h) = (w, h);
        var seen = new HashSet<string>();
        var screen = new SKRect(-0.5f, -0.5f, w + 0.5f, h + 0.5f);
        void Look()
        {
            foreach (var z in _ui.Touch.Zones)
            {
                Assert.True(screen.Contains(z.Area), $"{z.Id} is off the screen: {z.Area}");
                Assert.True(z.Area.Width >= 24 && z.Area.Height >= 17, $"{z.Id} is too small: {z.Area.Width:0}x{z.Area.Height:0}");
                seen.Add(z.Id.Split(':')[0]);
                if (z.Id.StartsWith("mute:")) seen.Add(Params.RowOn(int.Parse(z.Id[5..])).ToString());
                if (z.Id == "line-on") seen.Add((ParamId.LineOn1 + (_line) * Params.LineStride).ToString());
            }
        }
        foreach (var (s, t) in Pages)
        {
            _line = t;
            Go(s, t);
            Look();
            if (s == 1 && t == 0) { Tap("LfoSync:1"); Look(); Tap("LfoSync:2"); Look(); }
            if (s == 5 && t == 0) { _app.SetSong(20, new(1, 200)); Frame(); Tap("page+"); Tap("slot:20"); Look(); _app.SetSong(20, default); Frame(); }
            if (s == 5 && t == 1) { Tap("endless"); Look(); Tap("endless"); Tap("mood"); Look(); Tap("close"); }
            if (s is 2 or 3 or 4 && !(s == 2 && t == 2)) { _app.SetBars(4); _app.Set(ParamId.NoteGrid, 2); Frame(); Look(); _app.SetBars(120); Frame(); Look(); _app.SetBars(1); _app.Set(ParamId.NoteGrid, 0); Frame(); }
            if (s == 2 && t < 2)
                foreach (string row in _ui.Touch.Zones.Select(z => z.Id).Where(i => i.StartsWith("row:")).ToList()) { Tap(row); Look(); }
            for (int g = 0; s == 7 && t == 1 && g < Mix.Groups; g++) { Tap($"group:{g}"); Look(); }
        }
        var named = new Dictionary<ParamId, string> { [ParamId.Play] = "play", [ParamId.Pattern] = "pattern", [ParamId.Scale] = "key", [ParamId.ScaleRoot] = "key", [ParamId.KeyLock] = "in-key", [ParamId.Endless] = "endless", [ParamId.EndlessMood] = "mood", [ParamId.EndlessGenre] = "genre", [ParamId.EndlessStyle] = "genre", [ParamId.LeadPoly] = "poly",
            [ParamId.WaveShape1] = "wave", [ParamId.WaveShape2] = "wave", [ParamId.WaveShape3] = "wave", [ParamId.WaveShape4] = "wave", [ParamId.WaveShape5] = "wave", [ParamId.WaveShape6] = "wave-lfo1", [ParamId.WaveShape7] = "wave-lfo2" };
        // Which kit a drum comes from is chosen by name from the Sounds and Kits lists.
        Assert.Empty(Params.All.Where(p => p.Id is < ParamId.DrumSound1 or > ParamId.DrumSound13).Where(p => !seen.Contains(named.GetValueOrDefault(p.Id, p.Id.ToString()))).Select(p => p.Id));
    }
    private int _line;

    [Fact]
    public void KnobsTurnResetAndUndo()
    {
        Go(0, 0);
        var k = Mid(Area("Cutoff1"));
        float before = _app.Get(ParamId.Cutoff1);
        Drag(0, k, new(k.X, k.Y - 60));
        Assert.InRange(_app.Get(ParamId.Cutoff1), before + 0.15f, before + 0.3f);
        Tap("undo");
        Assert.Equal(before, _app.Get(ParamId.Cutoff1));
        Drag(0, k, new(k.X, k.Y + 60));
        Assert.True(_app.Get(ParamId.Cutoff1) < before);
        _now += 1000;
        for (int i = 0; i < 2; i++) { _ui.Touch.Down(0, k); _ui.Touch.Up(0, k); _now += 100; }
        Assert.Equal(before, _app.Get(ParamId.Cutoff1));
    }

    [Fact]
    public void ATapOnAKnobChangesNothing()
    {
        Go(0, 0);
        float before = _app.Get(ParamId.Pitch1);
        var k = Mid(Area("Pitch1"));
        _ui.Touch.Down(0, k); _ui.Touch.Move(0, new(k.X + 2, k.Y + 3)); _ui.Touch.Up(0, k);
        Assert.Equal(before, _app.Get(ParamId.Pitch1));
    }

    [Fact]
    public void TwoKnobsTurnAtOnce()
    {
        Go(0, 0);
        var (a, b) = (Mid(Area("Cutoff1")), Mid(Area("Reso1")));
        float cut = _app.Get(ParamId.Cutoff1), reso = _app.Get(ParamId.Reso1);
        _ui.Touch.Down(0, a); _ui.Touch.Down(1, b);
        for (int i = 1; i < 15; i++) { _ui.Touch.Move(0, new(a.X, a.Y + 4 * i)); _ui.Touch.Move(1, new(b.X, b.Y - 4 * i)); Frame(); }
        Assert.True(_app.Get(ParamId.Cutoff1) < cut - 0.1f);
        Assert.True(_app.Get(ParamId.Reso1) > reso + 0.1f);
    }

    [Fact]
    public void LongPressShowsAControlsDetailsAndCoversThePage()
    {
        Go(0, 0);
        _ui.Touch.Down(0, Mid(Area("Reso1")));
        _now += 700;
        Frame(); Frame();
        _ui.Touch.Up(0, default);
        float v = _app.Get(ParamId.Reso1);
        Tap("fine+");
        Assert.Equal(v + 0.005f, _app.Get(ParamId.Reso1), 4);
        Tap(new SKPoint(200, 60)); // the shade, not the display behind it
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id == "fine+");
        Assert.False(_ui.Back());
    }

    [Fact]
    public void StepsTapThroughTheirKindsAndAQuickSwipePaintsEveryOne()
    {
        Go(2, 0);
        var r = Area("steps");
        SKPoint Step(int i) => new(r.Left + r.Width * (i % 8 + 0.5f) / 8, r.Top + r.Height * (i / 8 + 0.5f) / 2);
        foreach (var want in new[] { Hit.On, Hit.Accent, Hit.Maybe, Hit.Off }) { Tap(Step(3)); Assert.Equal(want, _app.EditPattern.Drums[0, 3]); }
        Drag(0, Step(8), Step(15), 2);
        Assert.Equal("........xxxxxxxx", _app.EditPattern.DrumText(0));
        Tap("undo");
        Assert.Equal("................", _app.EditPattern.DrumText(0));
        Tap("row:5");
        Tap(Step(0));
        Assert.Equal(Hit.On, _app.EditPattern.Drums[5, 0]);
        Tap("mute:5");
        Assert.Equal(1, _app.Get(ParamId.DrumOn6));
    }

    /// <summary>Where a 64th and a row (counted from the top of what is on screen) are in the piano roll, which starts at the left edge.</summary>
    private SKPoint Roll(float tick, float down, int span = 32) { var r = Area("roll"); return new(r.Left + r.Width * tick / span, r.Top + down); }

    [Fact]
    public void TheRollAddsMovesStretchesAndRemovesNotes()
    {
        Go(4, 2);
        Tap(Roll(9, 100));
        var note = _app.EditPattern.Ticks[1, 8];
        Assert.Equal(4, note.Length);
        Drag(0, Roll(9, 100), new(Roll(17, 100).X, Roll(9, 100).Y - 54)); // two steps later and two rows up
        Assert.True(_app.EditPattern.Ticks[1, 8].IsRest);
        Assert.Equal(note with { Note = (byte)(note.Note + 2) }, _app.EditPattern.Ticks[1, 16]);
        Tap("undo");
        Assert.Equal(note, _app.EditPattern.Ticks[1, 8]);
        Drag(0, Roll(11.7f, 100), Roll(19.7f, 100)); // by its end
        Assert.Equal(12, _app.EditPattern.Ticks[1, 8].Length);
        Tap(Roll(9, 180)); // another note at the same time
        Assert.Equal(2, _app.EditPattern.Ticks[1, 8].Count);
        Tap("accent");
        Assert.True(_app.EditPattern.Ticks[1, 8].Accent);
        Tap("remove");
        Assert.Equal(note with { Length = 12, Accent = true }, _app.EditPattern.Ticks[1, 8]);
        Tap(Roll(9, 100)); // chooses it
        Tap(Roll(9, 100)); // takes it away
        Assert.True(_app.EditPattern.Ticks[1, 8].IsRest);
        var before = _app.Patch.ToJson();
        Drag(0, Roll(20, 60), Roll(5, 160)); // an empty place only looks around
        Assert.Equal(before, _app.Patch.ToJson());
    }

    [Fact]
    public void TheRollKeepsNotesInKeyAndWritesDrums()
    {
        _app.Set(ParamId.Scale, 3); _app.Set(ParamId.ScaleRoot, 9);
        Go(4, 1);
        for (int i = 0; i < 6; i++) Tap(Roll(i * 4 + 1, 40 + i * 27));
        Assert.All(_app.EditPattern.Notes.Where(n => !n.IsRest), n => Assert.Equal(n.Note, _app.InKey(n.Note)));
        Assert.Equal(6, _app.EditPattern.Notes.Count(n => !n.IsRest));
        Go(4, 0);
        var r = Area("roll");
        Tap(new SKPoint(Roll(5, 0).X, r.Bottom - 8)); // the kick is the lowest row
        Assert.Equal(Hit.On, _app.EditPattern.Hits[Groove.Kick, 4]);
        Tap("loud"); Tap("hit-roll"); Tap("hit-roll");
        Assert.Equal(4, _app.HitsIn(Groove.Kick, 4));
        Drag(0, new(Roll(4.4f, 0).X, r.Bottom - 8), new(Roll(12.4f, 0).X, r.Bottom - 8));
        Assert.Equal(Hit.Accent, _app.EditPattern.Hits[Groove.Kick, 12]);
        Assert.Equal(3, _app.HitsIn(Groove.Kick, 4));
    }

    [Fact]
    public void EveryVisualizerDrawsAndIsRemembered()
    {
        _app.Set(ParamId.Endless, 1);
        for (int i = 0; i < 40; i++) _app.Engine.Process(new float[9600]);
        Go(0, 0);
        Tap("more"); Tap("full");
        var seen = new HashSet<DisplayMode>();
        for (int i = 0; i < Enum.GetValues<DisplayMode>().Length; i++)
        {
            var mode = Enum.Parse<DisplayMode>(_app.Settings.Visualizer);
            seen.Add(mode);
            using var bmp = new SKBitmap(200, 300);
            using var c = new SKCanvas(bmp);
            for (int f = 0; f < 6; f++) { _app.Engine.Process(new float[3200]); _ui.Draw(c, 200, 300, default); }
            Assert.True(bmp.Pixels.Take(200 * 200).Distinct().Count() > 5, $"{mode} is empty");
            Frame();
            Tap("visual-next");
        }
        Assert.Equal(Enum.GetValues<DisplayMode>().Length, seen.Count);
        Tap("visual-back");
        Assert.Equal(DisplayMode.Standing, Enum.Parse<DisplayMode>(new PresetStore(_app.Store.Root).LoadSettings().Visualizer));
        Tap("visual-turns");
        Assert.True(_app.Settings.VisualizerChanges);
        Assert.True(_ui.Back());
    }

    [Fact]
    public void AMoodIsChosenFromItsList()
    {
        Go(5, 1);
        Tap("mood"); Tap("mood:3");
        Assert.Equal(3, _app.Get(ParamId.EndlessMood));
        Assert.Equal(2, _app.Get(ParamId.EndlessDrums));
    }

    [Fact]
    public void TheSecondLfoCanRunAtARatioOfTheFirst()
    {
        Go(1, 0);
        Tap("LfoSync:2");
        Assert.Equal((0f, 1f, 0f, 1f), (_app.Get(ParamId.DestOsc1), _app.Get(ParamId.DestOsc2), _app.Get(ParamId.DestFilter1), _app.Get(ParamId.DestFilter2)));
        Tap("ratio:3");
        Assert.Equal(3f, Params.Ratio(_app.Get(ParamId.LfoRatio)), 0.0001f);
        foreach (var (text, ratio) in new[] { ("1.5", 1.5f), ("4/3", 4 / 3f), (" 5:4 ", 1.25f), ("0,3x", 0.3f), ("abc", 0.3f), ("0", 0.3f), ("99", 0.3f), ("1/0", 0.3f), ("", 0.3f) })
        {
            _typed = text;
            Tap("ratio-type");
            Assert.Equal(ratio, Params.Ratio(_app.Get(ParamId.LfoRatio)), 0.0001f);
        }
    }

    [Fact]
    public void AWaveIsDrawnWithAFingerAndGivenToAnotherPart()
    {
        Go(0, 1);
        Tap("wave");
        var board = Area("wave-board").Inset(8, 10);
        SKPoint At(float x, float y) => new(board.Left + board.Width * x, board.MidY - y * board.Height / 2);
        _ui.Touch.Down(0, At(0.1f, 0.8f)); _ui.Touch.Move(0, At(0.5f, 0.8f)); _ui.Touch.Move(0, At(0.9f, -0.6f)); _ui.Touch.Up(0, At(0.9f, -0.6f));
        Assert.Equal(Waves.FirstMine, _app.WaveOf(1));
        var drawn = _app.Patch.Waves[0]!;
        Assert.Equal(0.8f, drawn[Waves.Points * 3 / 10], 0.03f);
        Assert.Equal(0.1f, drawn[Waves.Points * 7 / 10], 0.03f);
        Tap("wave-part:5"); Tap($"wave:{Waves.FirstMine}");
        Assert.Equal(Waves.FirstMine, _app.WaveOf(5));
        Tap("wave-undo"); Tap("wave-undo");
        Assert.Null(_app.Patch.Waves[0]);
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(640, 360)] [InlineData(800, 1280)]
    public void AGenreIsChosenFromItsList(float w, float h)
    {
        (_w, _h) = (w, h);
        Go(5, 1);
        void Fits(string id) => Assert.True(Area(id) is { Height: >= 28, Width: >= 60 } a && a.Bottom <= h, $"{id}: {Area(id)}");
        Tap("genre");
        for (int tab = 0; tab < 2; tab++)
        {
            Tap($"genre-tab:{tab}");
            for (int i = 0; i < Genre.All.Length; i++) if (Genre.All[i].World == (tab == 1)) Fits($"genre:{i}");
        }
        Tap("genre-tab:2");
        for (int i = 0; i < GenreStyle.Of[0].Length; i++) Fits($"way:{i}");
        Tap("close"); Tap("mood");
        for (int i = 0; i < Mood.All.Length; i++) Fits($"mood:{i}");
        Tap("close");
        int reggae = Array.FindIndex(Genre.All, g => g.Name == "Reggae");
        Tap("genre"); Tap("genre-tab:1"); Tap($"genre:{reggae}"); Tap("way:2");
        Assert.Equal(2, _app.Get(ParamId.EndlessStyle));
        Tap("close");
        Assert.Equal(reggae, _app.Get(ParamId.EndlessGenre));
        Tap("genre"); Tap("genre-tab:0"); Tap("genre:0");
        Assert.Equal(0, _app.Get(ParamId.EndlessStyle)); // each genre starts with its usual one
        Assert.Equal(0, _app.Get(ParamId.EndlessGenre));
    }

    [Fact]
    public void EndlessMusicStartsAndStopsFromItsPage()
    {
        Go(5, 1);
        Tap("endless");
        for (int i = 0; i < 60; i++) _app.Engine.Process(new float[9600]);
        Tap("endless-new");
        Tap("EndlessDrums:2");
        foreach (var (s, t) in Pages) { Go(s, t); }
        Assert.Equal(-1, _app.Engine.Groove.PlayingPattern);
        Go(5, 1);
        Tap("endless");
        Assert.Equal(0, _app.Get(ParamId.Play));
    }

    [Fact]
    public void AnInstrumentGetsItsOwnTimeSignature()
    {
        Go(2, 0);
        Tap("row:3"); Tap("meter"); Tap($"meter:{Meter.Find("3/4")}"); Tap("close");
        Assert.Equal(48, _app.EditPattern.EndOf(Groove.Hat));
        Assert.Equal(64, _app.EditPattern.EndOf(Groove.Kick));
        var steps = Area("steps");
        var was = _app.EditPattern.Drums[Groove.Hat, 11];
        Tap(new SKPoint(steps.Right - 8, steps.Bottom - 8)); // the twelfth step is the last
        Assert.NotEqual(was, _app.EditPattern.Drums[Groove.Hat, 11]);

        Go(2, 2);
        Tap("meters"); Tap($"track:{Groove.LineTrack(1)}"); Tap($"meter:{Meter.Find("5/4")}"); Tap("meter-list"); Tap("close");
        Assert.Equal(80, _app.EditPattern.Span(1));
        Go(3, 1);
        Tap("part:1"); Tap("note:3");
        Assert.False(_app.EditPattern.Notes[1, 19].IsRest);
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id == "note:4");
        Go(4, 1 + 1);
        Tap("meter"); Tap("meter:0"); Tap("close");
        Assert.Equal(64, _app.EditPattern.Span(1));
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(640, 360)]
    public void TheWholeKitGetsOneTimeSignature(float w, float h)
    {
        (_w, _h) = (w, h);
        Go(2, 0);
        Tap("meter"); Tap("meter-for:1"); Tap($"meter:{Meter.Find("7/8")}");
        Assert.All(Enumerable.Range(0, Groove.DrumCount), d => Assert.Equal(56, _app.EditPattern.EndOf(d)));
        Assert.Equal(64, _app.EditPattern.Span(0));
        for (int m = 0; m < Meter.All.Length; m++) Assert.True(Area($"meter:{m}") is { Height: >= 30, Width: >= 40 } a && a.Bottom <= h, $"{m}: {Area($"meter:{m}")}");
        Tap("meter-for:0"); Tap($"meter:{Meter.Find("3/4")}"); Tap("close");
        Assert.Equal((48, 56), (_app.EditPattern.EndOf(Groove.Kick), _app.EditPattern.EndOf(Groove.Snare)));
        Go(2, 2);
        Tap("meters"); Tap("meter-everything"); Tap("meter:0"); Tap("meter-list"); Tap("meter-kit"); Tap($"meter:{Meter.Find("5/4")}");
        Assert.All(Enumerable.Range(0, Groove.TrackCount), t => Assert.Equal(t < Groove.DrumCount, _app.EditPattern.IsOwn(t)));
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(640, 360)]
    public void RandomKeepsToTheChosenStyle(float w, float h)
    {
        (_w, _h) = (w, h);
        Go(3, 0);
        Tap("style");
        for (int line = -1; line < 3; line++)
        {
            Tap($"style-for:{line}");
            for (int i = 0; i < PartStyle.For(line).Length; i++) Assert.True(Area($"style:{i}") is { Height: >= 30, Width: >= 40 } a && a.Bottom <= h, $"{line} {i}: {Area($"style:{i}")}");
        }
        Tap("style-for:0"); Tap("style:5");
        Assert.Equal("Walking", PartStyle.Bass[_app.StyleOf(0)].Name);
        Assert.Contains(Enumerable.Range(0, 16), i => !_app.EditPattern.Notes[0, i].IsRest);
        Tap("style-all"); Tap("style-undo"); Tap("close"); Tap("random-line"); if (h > 400) Tap("random-all");
        Assert.Equal(5, _app.StyleOf(0));
        Go(2, 0);
        Tap("style"); Tap("style:2"); Tap("close"); Tap("make");
        Assert.Equal(2, _app.StyleOf(-1));
        _app.SetBars(4);
        Tap("style"); Tap("close"); Tap("kits");
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(640, 360)] [InlineData(1088, 680)]
    public void SamplesAreImportedChosenEditedAndMadeIntoKits(float w, float h)
    {
        (_w, _h) = (w, h);
        var sheet = new[] { "sample:", "pack", "edit-", "root", "target", "import", "mic", "own-sound", "my-samples", "save-kit", "kit:" };
        void AllThere() { foreach (var z in _ui.Touch.Zones.Where(z => sheet.Any(z.Id.StartsWith) && !z.Id.StartsWith("sample:") && !z.Id.StartsWith("pack:") && !z.Id.StartsWith("kit:"))) Assert.True(z.Area is { Width: >= 36, Height: >= 30 } && z.Area.Top >= 0 && z.Area.Bottom <= h, $"{z.Id}: {z.Area}"); }
        var tone = new float[48000];
        for (int i = 0; i < 24000; i++) tone[i * 2] = tone[i * 2 + 1] = 0.3f * MathF.Sin(i * 0.05f);
        string folder = Path.Combine(_dir, "Dusty");
        Directory.CreateDirectory(folder);
        foreach (string n in new[] { "Kick 1", "Snare 1", "Pad C3" }) WavFile.Write(Path.Combine(folder, n + ".wav"), new(n, tone, 48000));

        Go(2, 0); Tap("sounds"); AllThere(); Tap("my-samples"); AllThere(); Tap("import");
        _ui.Import([folder]);
        for (int i = 0; i < 200 && _ui.Touch.Zones.All(z => z.Id != "pack-kit"); i++) { Thread.Sleep(20); Frame(); }
        AllThere();
        Tap("sample:0"); // the one that suits the drum it was opened for comes first
        Assert.Equal("Dusty/Kick 1", _app.Patch.SoundOf(Groove.Kick));
        Tap("target+"); Tap("sample:0");
        Assert.Equal("Dusty/Snare 1", _app.Patch.SoundOf(Groove.Snare));
        Tap("own-sound");
        Assert.Null(_app.Patch.SoundOf(Groove.Snare));
        Tap("pack-kit");
        Assert.NotNull(_app.Patch.SoundOf(Groove.Snare));

        Tap("sample:0:0"); AllThere();
        var wave = Area("wave-mark");
        Assert.True(wave.Height > 40);
        Drag(0, new(wave.Left + 14, wave.MidY), new(wave.Left + wave.Width / 4, wave.MidY));
        Tap("edit-play"); Tap("edit-trim"); Tap("edit-loud"); Tap("root+"); Tap("edit-loop"); AllThere();
        foreach (string id in new[] { "edit-in", "edit-out", "edit-reverse", "edit-silence", "edit-mark" }) Tap(id);
        Tap("close");
        Assert.Contains(_ui.Touch.Zones, z => z.Id == "edit-save"); // asks first
        Tap("edit-save");
        Assert.InRange(_app.Store.LoadSample("Dusty/Snare 1").Frames, 16000, 19500);
        Assert.True(_app.Store.LoadSample("Dusty/Snare 1") is { RootSure: true, Loops: true });
        _typed = "Mine/../x"; Tap("edit-new");
        Assert.Contains("Dusty/Mine x", _app.Store.Samples("Dusty"));
        Tap("close"); Tap("pack-back"); Tap("pack:0");
        Assert.True(_ui.Back()); Frame();
        Tap("pack:0:0"); Tap("pack:0:0");
        Assert.Empty(_app.Store.Packs());
        Tap("close");

        Go(2, 0); Tap("kits"); AllThere(); _typed = "My kit"; Tap("save-kit"); Tap("tone:1"); Tap("kit:0");
        Assert.Equal("Dusty/Kick 1", _app.Patch.SoundOf(Groove.Kick));
        foreach (var (s, t) in new[] { (0, 0), (0, 1), (3, 0), (3, 2) }) { Go(s, t); Tap("sounds"); Tap("my-samples"); AllThere(); Tap("close"); }
        Go(0, 1); Tap("drone-on"); Assert.Equal(1, _app.Get(ParamId.DroneOn2));
        Go(0, 2); Tap("DroneOn2"); Assert.Equal(0, _app.Get(ParamId.DroneOn2));
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(640, 360)]
    public void TripletsArePlacedByTapping(float w, float h)
    {
        (_w, _h) = (w, h);
        void AllThere()
        {
            foreach (var z in _ui.Touch.Zones.Where(z => z.Id.StartsWith("triplet"))) Assert.True(z.Area is { Width: >= 24, Height: >= 24 } && z.Area.Bottom <= h, $"{z.Id}: {z.Area}");
        }
        Go(3, 1);
        _app.ClearPattern();
        Tap("note:4");
        Tap("triplet");
        AllThere();
        Tap("triplet-shape:1"); Tap("triplet:2");
        Assert.Equal([16, 21, 26], Enumerable.Range(0, 64).Where(t => !_app.EditPattern.Ticks[1, t].IsRest));
        Tap("triplet-at:8"); Tap("triplet:3");
        Assert.Equal([16, 21, 26, 32, 34, 37], Enumerable.Range(0, 64).Where(t => !_app.EditPattern.Ticks[1, t].IsRest));
        Tap("triplet-at:9"); Tap("triplet-out");
        Assert.Equal([16, 21, 26, 32], Enumerable.Range(0, 64).Where(t => !_app.EditPattern.Ticks[1, t].IsRest));
        Tap("close");
        byte second = _app.EditPattern.Ticks[1, 21].Note;
        Tap("note:5"); Tap("higher"); // the second note on its own
        Assert.True(_app.EditPattern.Ticks[1, 21].Note > second && _app.EditPattern.Ticks[1, 16].Note < second);

        Go(2, 0);
        Tap($"row:{Groove.Pedal}"); Tap("triplet"); AllThere(); Tap("triplet-at:4"); Tap("triplet:4"); Tap("close");
        Assert.Equal([16, 17, 18], Enumerable.Range(0, 64).Where(t => _app.EditPattern.Hits[Groove.Pedal, t] != Hit.Off));
        for (int grid = 1; grid < 3; grid++) { Tap($"NoteGrid:{grid}"); Tap("triplet"); AllThere(); Tap("close"); }
        _app.SetBars(4);
        Tap("triplet"); AllThere(); Tap("triplet-part+"); Tap("close");
        for (int part = 0; part < 4; part++) { Go(4, part); Tap("triplet"); }
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(640, 360)] [InlineData(1088, 680)]
    public void TimeSignaturesCanBeMadeKeptAndUsed(float w, float h)
    {
        (_w, _h) = (w, h);
        int M(string name) => Meter.Find(name);
        void Fits(params string[] ids)
        {
            foreach (var z in _ui.Touch.Zones.Where(z => ids.Any(z.Id.StartsWith))) Assert.True(z.Area is { Width: >= 40, Height: >= 30 } a && a.Top >= 0 && a.Bottom <= h && a.Right <= w, $"{z.Id}: {z.Area}");
        }
        // From the menu: 13/8 is offered, and others are typed or stepped to.
        Go(0, 0);
        Tap("more"); Tap("own-meters"); Fits("over", "under", "own-save");
        Tap("own-save");
        Assert.Equal([M("13/8")], _app.OwnMeters);
        Tap("own-save"); // already there
        Tap("over+"); Tap("over+"); Tap("under:16"); foreach (string u in new[] { "under:2", "under:8", "under:4", "under:16" }) { for (int i = 0; i < 20; i++) Tap("over-"); Tap(u); }
        _typed = "15/16"; Tap("over-type"); Tap("own-save");
        Assert.Single(_app.OwnMeters); // 15/16 always was
        _typed = "10/4"; Tap("over-type"); Tap("own-save");
        _typed = "9/7"; Tap("over-type"); _typed = "11"; Tap("over-type"); Tap("own-save");
        Assert.Equal(new[] { "10/4", "11/4", "13/8" }.Select(M).Order(), _app.OwnMeters);
        Assert.Equal(_app.OwnMeters.Select(m => Meter.Every[m].Name), new PresetStore(_app.Store.Root).LoadSettings().Meters);
        Tap("own:0:0"); Tap("own:0:0");
        Assert.Equal(2, _app.OwnMeters.Count);
        Tap("close");

        // While choosing one for a drum.
        Go(2, 0);
        Tap("meter"); Tap("meter-own"); _typed = "17/8"; Tap("over-type"); Tap("own-save");
        Assert.Equal(17 * 8, _app.EditPattern.EndOf(_app.EditPattern.IsOwn(Groove.Kick) ? Groove.Kick : -1));
        for (int n = 21; _app.OwnMeters.Count < Controller.MostMeters; n += 2) Assert.True(_app.SaveMeter(M($"{n}/16")));
        Assert.False(_app.SaveMeter(M("19/8")));
        _app.SetMeter(Groove.Kick, M("37/16")); // in neither list
        Frame();
        foreach (int m in _app.OwnMeters.Append(M("37/16")).Append(M("4/4"))) Assert.Contains(_ui.Touch.Zones, z => z.Id == $"meter:{m}");
        Fits("meter:", "meter-own");
        Tap("meter-for:1"); Tap($"meter:{M("17/8")}"); Tap("close");

        // The whole of a long bar can be reached, a part at a time.
        Tap("beat-part:1");
        var steps = Area("steps");
        Tap(new SKPoint(steps.Left + 5, steps.Top + 5));
        Assert.NotEqual(Hit.Off, _app.EditPattern.Drums[Groove.Kick, 17]);
        Tap("triplet"); Tap("triplet-part+"); Tap("close");
        _app.SetMeter(Groove.Kick, M("16/4")); _app.Set(ParamId.NoteGrid, 2); Frame();
        for (int i = 0; i < 20; i++) Tap("beat-part+");
        steps = Area("steps");
        Tap(new SKPoint(steps.Right - 5, steps.Bottom - 5));
        Assert.NotEqual(Hit.Off, _app.EditPattern.HitAt(Groove.Kick, 255));
    }

    [Fact]
    public void EveryPageDrawsWithEverySignature()
    {
        foreach (int m in Enumerable.Range(0, Meter.All.Length).Concat(new[] { "3/16", "7/2", "16/4", "13/8", "29/16", "31/8", "61/16" }.Select(Meter.Find)))
        {
            for (int t = 0; t < Groove.TrackCount; t++) _app.SetMeter(t, t % 3 == 0 ? m : (m + t) % Meter.All.Length);
            _app.Set(ParamId.NoteGrid, m % 3);
            _app.SetBars(m % 2 == 0 ? 4 : 1);
            _app.Set(ParamId.Play, m % 2);
            for (int i = 0; i < 8; i++) _app.Engine.Process(new float[9600]);
            for (int t = 0; t < 4; t++) { Go(4, t); if (t < 3) Go(3, t); }
            Go(2, 0);
            for (int d = 0; d < Groove.DrumCount; d++) Tap($"row:{d}");
            Go(2, 1);
        }
    }

    [Fact]
    public void PartsAreCopiedSavedAndDroppedIn()
    {
        _app.EditPattern.Line(0, "33 - 36 - - - - - - - - - - - - -");
        Go(4, 1);
        Tap("select");
        Drag(0, Roll(1, 50), Roll(15, 60));
        Tap("range-copy");
        Tap(Roll(17, 50));
        Tap("range-paste");
        Assert.Equal(33, _app.EditPattern.Ticks[0, 16].Note);
        Assert.Equal(36, _app.EditPattern.Ticks[0, 24].Note);
        _typed = "My riff";
        Tap("range-save");
        Assert.Equal(["My riff"], _app.Store.Clips());
        Tap("range-delete");
        Assert.True(_app.EditPattern.Ticks[0, 16].IsRest);
        Tap("done");
        Tap("bars+");
        Tap("drop"); Tap("kind:Mine"); Tap("place:1"); Tap("clip:0");
        Assert.Equal(33, _app.EditPattern.Ticks[0, 64].Note);
        Tap("kind:Chords"); Tap("place:0"); Tap("clip:3");
        Assert.Equal(4, _app.EditPattern.Bars);
        Assert.True(_app.EditPattern.Ticks[0, 192].IsChord);
        Assert.Equal(1, _app.Get(ParamId.Play));
        Tap("kind:Mine"); Tap("clip:0:1"); Tap("clip:0:1");
        Assert.Empty(_app.Store.Clips());
        Tap("close");
    }

    [Fact]
    public void WhilePlayingEverythingShowsUntilAPartIsOpened()
    {
        _app.EditPattern.Drum(0, "X...").Line(1, "72 - 74 -");
        Go(4, 0);
        Assert.Contains(_ui.Touch.Zones, z => z.Id == "roll");
        Tap("play");
        _app.Engine.Process(new float[960]);
        Frame();
        Assert.Equal(4, _ui.Touch.Zones.Count(z => z.Id.StartsWith("part-view:")));
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id == "roll");
        Tap("part-view:2");
        Tap(Roll(21, 60));
        Assert.Equal(1, _app.EditPattern.Ticks[1, 20].Count);
        Tap("everything");
        Assert.Contains(_ui.Touch.Zones, z => z.Id == "part-view:0");
        Tap("tab:Bass");
        Assert.Contains(_ui.Touch.Zones, z => z.Id == "roll");
    }

    [Fact]
    public void SoundsAreChosenByNameAndOneDrumIsRandomized()
    {
        Go(2, 0);
        Tap("kits"); Tap("tone:1");
        Assert.All(Enumerable.Range(0, Groove.DrumCount), d => Assert.Equal(1, _app.Get(ParamId.DrumSound1 + d)));
        Tap("close"); Tap("undo");
        Assert.Equal(0, _app.Get(ParamId.DrumSound4));
        Tap("row:10"); Tap("sounds"); Tap("tone:0"); Tap("close");
        Assert.Equal(2, _app.Get(ParamId.DrumSound11));
        Assert.Equal(0, _app.Get(ParamId.DrumSound1));
        Tap("random-one");
        Assert.Contains(_app.EditPattern.DrumText(10), ch => ch != '.');
        Assert.Equal("................", _app.EditPattern.DrumText(0));
        Go(3, 2); Tap("sounds"); Tap("tone:0"); Tap("close");
        Assert.True(Tones.ForLine(2)[0].Matches(_app.Patch));
        float pitch = _app.Get(ParamId.Pitch2);
        Go(0, 1); Tap("sounds"); Tap("tone:2"); Tap("close");
        Assert.True(Tones.ForDrone(1)[2].Matches(_app.Patch));
        Assert.Equal(pitch, _app.Get(ParamId.Pitch2));
        _app.Set(ParamId.KeyTarget, 6);
        Go(6, 0);
        Assert.Equal(Groove.RowCount, _ui.Touch.Zones.Count(z => z.Id.StartsWith("pad:")));
        var b = new float[960];
        for (int i = 0; i < 100; i++) _app.Engine.Process(b);
        Tap("pad:0");
        _app.Engine.Process(b);
        Assert.True(_app.Engine.Groove.TakePeak(1) > 0);
        Tap("more"); Tap("midi");
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id == "search"); // nothing wireless here
        Tap("close");
    }

    [Fact]
    public void NotesSwitchOnMoveAndTakeAccents()
    {
        Go(3, 0);
        Tap("note:4");
        Assert.Equal(36, _app.EditPattern.Notes[0, 4].Note);
        Tap("accent");
        Tap("slide");
        Assert.Equal(new NoteStep(36, true, true), _app.EditPattern.Notes[0, 4]);
        var n = Mid(Area("note:4"));
        Drag(0, n, new(n.X, n.Y - 40));
        Assert.InRange(_app.EditPattern.Notes[0, 4].Note, 38, 39);
        Tap("undo"); // the whole drag is one step
        Assert.Equal(36, _app.EditPattern.Notes[0, 4].Note);
        Tap("remove");
        Assert.True(_app.EditPattern.Notes[0, 4].IsRest);
    }

    [Fact]
    public void TheSecondLfoGetsItsOwnSpeedOnlyWhenOutOfSync()
    {
        _app.Set(ParamId.LfoRate, 0.4f);
        Go(1, 0);
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id == "LfoRate2");
        Tap("LfoSync:1");
        Assert.Equal(0.4f, _app.Get(ParamId.LfoRate2)); // no jump
        var k = Mid(Area("LfoRate2"));
        Drag(0, k, new(k.X, k.Y - 40));
        Assert.True(_app.Get(ParamId.LfoRate2) > 0.45f && _app.Get(ParamId.LfoRate) == 0.4f);
        float own = _app.Get(ParamId.LfoRate2);
        Tap("LfoSync:0");
        Assert.Equal(0, _app.Get(ParamId.LfoSync));
        Tap("LfoSync:1");
        Assert.Equal(own, _app.Get(ParamId.LfoRate2)); // remembered
        _app.Set(ParamId.LfoSync, 0);
        _app.Set(ParamId.LfoRate2, 0.7f); // as the panel's knob does
        Assert.Equal(1, _app.Get(ParamId.LfoSync));
    }

    [Fact]
    public void NotesStretchSidewaysAndGoDownTo64ths()
    {
        Go(3, 1);
        Tap("note:2");
        byte note = _app.EditPattern.Ticks[1, 8].Note;
        float cell = Area("note:3").Left - Area("note:2").Left;
        var n = Mid(Area("note:2"));
        Drag(0, n, new(n.X + 3 * cell + 9, n.Y));
        Assert.Equal(new NoteStep(note, Length: 16), _app.EditPattern.Ticks[1, 8]);
        n = Mid(Area("note:4")); // its tail can be dragged too
        Drag(0, n, new(n.X - cell - 9, n.Y));
        Assert.Equal(12, _app.EditPattern.Ticks[1, 8].Length);
        Tap("undo");
        Assert.Equal(16, _app.EditPattern.Ticks[1, 8].Length);

        Tap("NoteGrid:2");
        Tap("part:3");
        Tap("note:15");
        Assert.False(_app.EditPattern.Ticks[1, 63].IsRest);
        Tap("longer");
        Assert.Equal(1, _app.EditPattern.Ticks[1, 63].Length);
        Tap("shorter");
        Assert.Equal(0, _app.EditPattern.Ticks[1, 63].Length);
        Tap("NoteGrid:0"); // still there, and the first tap would choose it
        Assert.Equal(["1/64", "1/16", "3/16", "1 bar", "Fade"], new[] { 1, 4, 12, 64, 0 }.Select(PhoneApp.LengthName));
        Tap("remove");
        Assert.True(_app.EditPattern.Ticks[1, 63].IsRest);
    }

    [Fact]
    public void ChordsAndSlidesOnTheKeyboard()
    {
        Go(6, 0);
        _app.Set(ParamId.KeyTarget, 5);
        Frame();
        var r = Area("keys");
        SKPoint White(int i) => new(r.Left + r.Width * (i + 0.5f) / 8, r.Bottom - 20);
        _ui.Touch.Down(0, White(0)); _ui.Touch.Down(1, White(2));
        Assert.Equal(64, _app.Note);
        _ui.Touch.Move(1, White(4)); Assert.Equal(67, _app.Note);
        var b = new float[96000];
        _app.Engine.Process(b); _app.Engine.Process(b);
        Assert.True(b.Max(MathF.Abs) > 0.01f);
        _ui.Touch.CancelAll(); // a call comes in: no stuck notes
        Assert.Equal(-1, _app.Note);
        _app.Set(ParamId.KeyTarget, 0);
        Tap(new SKPoint(r.Left + r.Width / 8, r.Top + 10)); // black key between the first two
        Assert.Equal(61, _app.Note);
    }

    [Fact]
    public void CablesConnectByDraggingOrTappingAndCanBeSetAndUnplugged()
    {
        Go(1, 2);
        Drag(0, Mid(Area("out:Wave1Out")), Mid(Area("in:Cutoff2In")));
        Assert.Equal(new Cable(Jack.Wave1Out, Jack.Cutoff2In), Assert.Single(_app.Patch.Cables));
        var s = Area("cable");
        Tap(new SKPoint(s.Left + s.Width * 0.25f, s.MidY));
        Assert.Equal(-0.5f, _app.Patch.Cables[0].Level, 2);
        Tap("unplug");
        Assert.Empty(_app.Patch.Cables);
        Tap("out:KickOut"); Tap("in:Pwm1In");
        Assert.Equal(new Cable(Jack.KickOut, Jack.Pwm1In), Assert.Single(_app.Patch.Cables));
        var o = Mid(Area("out:Drone1Out"));
        Drag(0, o, new(o.X + 60, o.Y)); // let go half way: nothing
        Assert.Single(_app.Patch.Cables);
    }

    [Fact]
    public void PresetsLoadSaveAndNeedTwoTapsToDelete()
    {
        Go(0, 0);
        _typed = "My sound";
        Tap("presets"); Tap("save");
        Assert.Equal(["My sound"], _app.Store.UserPresets());
        Tap("presets");
        Tap(new SKPoint(60, Area("preset:2").MidY));
        Assert.Equal(PresetStore.Factory[1].Name, _app.Patch.Name);
        Tap("preset:0:1");
        Assert.Single(_app.Store.UserPresets());
        Tap("preset:0:1");
        Assert.Empty(_app.Store.UserPresets());
        var list = Mid(Area("preset:3"));
        Drag(0, new(60, list.Y), new(60, list.Y - 150), release: false);
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id == "preset:0"); // scrolled away
        Assert.Equal(PresetStore.Factory[1].Name, _app.Patch.Name);
        _ui.Touch.CancelAll();
        Assert.True(_ui.Back());
    }

    [Fact]
    public void ALongPieceIsBuiltBarByBar()
    {
        Go(4, 1);
        _typed = "30";
        Tap("bars");
        Assert.Equal(30, _app.EditPattern.Bars);
        Tap("bars+");
        Assert.Equal(31, _app.EditPattern.Bars);
        Tap(Mid(Area("roll"))); // the new bar is on screen
        Assert.Contains(Enumerable.Range(30 * 64, 64), t => !_app.EditPattern.Ticks[0, t].IsRest);
        Tap("drop"); Tap("place-end"); Tap("clip:0"); Tap("close");
        Assert.InRange(_app.EditPattern.Bars, 32, 35);
        Assert.Contains(Enumerable.Range(31 * 64, 64), t => !_app.EditPattern.Ticks[0, t].IsRest);
        _app.Set(ParamId.Play, 0);
        _typed = "nonsense"; Tap("bars");
        _typed = "300"; Tap("bars");
        Assert.InRange(_app.EditPattern.Bars, 32, 35);

        Go(2, 0);
        _typed = "20"; Tap("bar-type"); Tap("bar+"); Tap("row:0"); Tap(Mid(Area("steps")));
        Assert.Contains(Enumerable.Range(20 * 16, 16), i => _app.EditPattern.Drums[0, i] != Hit.Off);
        Go(3, 1);
        _typed = "12"; Tap("part-type"); Tap("note:3");
        Assert.False(_app.EditPattern.Ticks[1, 11 * 64 + 12].IsRest);

        Go(2, 0); // holding play starts from here
        _now += 1000;
        _ui.Touch.Down(0, Mid(Area("play"))); _now += 900; Frame(); _ui.Touch.Up(0, Mid(Area("play"))); Frame();
        _app.Engine.Process(new float[9600]);
        Assert.Equal(20, _app.Engine.Groove.Tick / 64);
    }

    [Theory]
    [InlineData(1, 2)] [InlineData(2, 1)]
    public void TheBeatPageHasSquaresForShorterNotes(int choice, int grid)
    {
        Go(2, 0);
        Tap($"row:{Groove.Hat}");
        Tap($"NoteGrid:{choice}");
        SKPoint Square(int i) { var r = Area("steps"); return new(r.Left + (i % 8 + 0.5f) * r.Width / 8, r.Top + (i / 8 + 0.5f) * r.Height / 2); }
        int[] Hits() => [.. Enumerable.Range(0, 64).Where(t => _app.EditPattern.Hits[Groove.Hat, t] != Hit.Off)];
        Tap(Square(1)); Tap(Square(3)); Tap(Square(3));
        Assert.Equal([grid, 3 * grid], Hits());
        Assert.Equal(Hit.Accent, _app.EditPattern.Hits[Groove.Hat, 3 * grid]);
        Tap("beat-part:1");
        Tap(Square(5));
        Assert.Equal([grid, 3 * grid, 21 * grid], Hits());
        Drag(0, Square(8), Square(15), 4); // paint a run
        Assert.Equal([grid, 3 * grid, 21 * grid, .. Enumerable.Range(24, 8).Select(i => i * grid)], Hits());
        _app.Undo(); Frame();
        Assert.Equal([grid, 3 * grid, 21 * grid], Hits());
        _now += 1000; _ui.Touch.Down(0, Square(5)); _now += 900; Frame(); _ui.Touch.Up(0, Square(5)); Frame();
        Assert.Equal(grid == 2 ? [2, 6, 42, 43] : [1, 3, 21], Hits());
        Tap("beat-part:0");
        for (int i = 0; i < 3; i++) Tap(Square(1));
        Assert.DoesNotContain(grid, Hits());
        Tap("NoteGrid:0");
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id.StartsWith("beat-part"));
        Tap(Square(3 * grid / 4)); // on sixteenths a square takes away all that is in it
        Assert.DoesNotContain(3 * grid, Hits());
    }

    private bool? _wireless;

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(640, 360)]
    public void HeadphoneSyncIsAdjustedAndRemembered(float w, float h)
    {
        (_w, _h) = (w, h);
        Frame(); Tap("more");
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id == "sync"); // nobody knows where the sound goes
        _wireless = false;
        Frame(); Tap("sync"); Frame();
        Assert.DoesNotContain(_ui.Touch.Zones, z => z.Id == "sync-later");
        _wireless = true;
        Frame();
        foreach (string id in new[] { "sync-earlier", "sync-reset", "sync-later", "sync-play" })
            Assert.True(Area(id) is { Width: >= 60, Height: >= 40 } a && a.Bottom <= h && a.Top >= 0, id);
        Tap("sync-later"); Tap("sync-later"); Tap("sync-earlier"); Tap("sync-later");
        Assert.Equal(40, _app.Store.LoadSettings().HeadphoneDelay);
        Tap("sync-reset");
        Assert.Equal(0, _app.Store.LoadSettings().HeadphoneDelay);
    }

    public static TheoryData<string> Looks => [.. Look.All.Select(l => l.Name)];

    [Theory]
    [MemberData(nameof(Looks))]
    public void EveryThemeCanBeRead(string name)
    {
        var l = Look.All.Single(l => l.Name == name);
        static double Light(SKColor c)
        {
            static double Of(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Of(c.Red) + 0.7152 * Of(c.Green) + 0.0722 * Of(c.Blue);
        }
        void Reads(string what, SKColor a, SKColor b, double least)
        {
            double x = Light(a), y = Light(b), contrast = (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
            Assert.True(contrast >= least, $"{name}: {what} has a contrast of {contrast:0.0}, not {least}");
        }
        foreach (var (where, on) in new[] { ("card", l.Card), ("raised", l.Raised), ("back", l.Back), ("floor", l.Floor) })
        {
            Reads($"text on {where}", l.Text, on, 7);
            Reads($"muted on {where}", l.Muted, on, 4.5);
        }
        SKColor[] accents = [l.Drone1, l.Drone2, l.Motion, l.Beat, l.Blue, l.Pink, l.Lime, l.Danger, l.Go];
        for (int i = 0; i < accents.Length; i++)
        {
            Reads($"accent {i} on card", accents[i], l.Card, 4.5);
            Reads($"accent {i} on raised", accents[i], l.Raised, 3.5);
            Reads($"ink on accent {i}", l.Ink, accents[i], 4.5);
        }
        // A moving background, bare and through a card.
        Assert.Equal(l.Trip != Trip.None, l.Swirl.Length >= 3);
        foreach (var s in l.Swirl)
        {
            var through = Theme.Mix(s, l.Card, Look.PanelAlpha / 255f);
            foreach (var on in new[] { s, through }) { Reads("text on the swirl", l.Text, on, 7); Reads("muted on the swirl", l.Muted, on, 4.5); }
            foreach (var a in accents) { Reads("accent on the swirl", a, s, 3.5); Reads("accent through a card", a, through, 4.5); }
        }
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(640, 360)] [InlineData(1088, 680)]
    public void ThemesChangeTheAppAndAreRemembered(float w, float h)
    {
        (_w, _h) = (w, h);
        Frame(); Tap("more"); Tap("themes");
        foreach (var look in Look.All)
        {
            var area = Area($"theme:{look.Name}");
            Assert.True(area.Width >= 60 && area.Height >= 34 && area.Bottom <= h, $"{look.Name}: {area}");
            Tap($"theme:{look.Name}");
            Assert.Same(look, Theme.Now);
        }
        Assert.Equal(Look.All[^1].Name, _app.Store.LoadSettings().Theme);
        Assert.True(Look.All.Length >= 10);
        Theme.Use("Nothing like it");
        Assert.Same(Look.All[0], Theme.Now);
        foreach (var look in Look.All.Where(l => l.Light))
        {
            Theme.Use(look.Name);
            foreach (var (s, t) in Pages) Go(s, t);
            Assert.Same(look, Theme.Now); // drawing the visualizer puts it back
        }
        Theme.Use(null);
    }

    [Fact]
    public void SongsHavePagesOfSlots()
    {
        Go(5, 0);
        for (int i = 0; i < 16; i++) { Tap($"slot:{i}"); Tap("slot-pattern:1"); }
        Tap("page+");
        Tap("slot:16"); Tap("slot-pattern:3");
        _typed = "100"; Tap("slot-bars:5");
        Assert.Equal(new SongSlot(3, 100), _app.Patch.Groove.Song[16]);
        Tap("slot-double");
        Assert.Equal(new SongSlot(3, 100), _app.Patch.Groove.Song[17]);
        Tap("page-"); Tap("slot:0"); Tap("slot-remove");
        Assert.Equal((17, new SongSlot(3, 100)), (_app.Patch.Groove.SongUsed, _app.Patch.Groove.Song[15]));
        Tap("page+"); Tap("slot:16"); Tap("slot-play");
        _app.Engine.Process(new float[9600]);
        Assert.Equal((16, 2), (_app.Engine.Groove.SongPosition, _app.Engine.Groove.PlayingPattern));
        for (int i = 0; i < 10; i++) _app.Undo();
        Frame();
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(914, 411)]
    public void ALongPatternIsQuickToDraw(float w, float h)
    {
        (_w, _h) = (w, h);
        _app.NewBeat(); _app.NewLines();
        _app.SetBars(Groove.MaxBars);
        _app.Set(ParamId.Play, 0);
        for (int playing = 0; playing < 2; playing++)
        {
            _app.PlayFrom(200);
            if (playing == 0) _app.Set(ParamId.Play, 0);
            _app.Engine.Process(new float[9600]);
            foreach (var (s, t) in Pages)
            {
                Go(s, t);
                for (int i = 0; i < 5; i++) Frame();
                double Time() { var c = System.Diagnostics.Stopwatch.StartNew(); Frame(); return c.Elapsed.TotalMilliseconds; }
                double best = Enumerable.Range(0, 8).Min(_ => Time());
                // The computer may be busy with something else for a moment. A page that is slow itself stays slow.
                for (var trying = System.Diagnostics.Stopwatch.StartNew(); best >= 12 && trying.ElapsedMilliseconds < 3000;) best = Math.Min(best, Time());
                Assert.True(best < 12, $"Page {s}/{t} takes {best:0.0} ms");
                if (Environment.GetEnvironmentVariable("TIMES") is { } file) File.AppendAllText(file, $"{w} {playing} {s}/{t} {best:0.00}\n");
            }
        }
    }

    [Fact]
    public void SongSlots()
    {
        Go(5, 0);
        Tap("slot:2"); Tap("slot-pattern:2"); Tap("slot-bars:3"); Tap("slot-parts:1"); Tap("Chain:4");
        Assert.Equal(new SongSlot(2, 8, Parts.Drums), _app.Patch.Groove.Song[2]);
        Assert.Equal(4, _app.Get(ParamId.Chain));
        Tap("slot-pattern:0");
        Assert.Equal(default, _app.Patch.Groove.Song[2]);
    }

    [Fact]
    public void MixerFadersMuteSoloAndEffects()
    {
        Go(7, 0);
        var f = Mid(Area("GroupLevel2"));
        Tap(new SKPoint(f.X, Area("GroupLevel2").Bottom - 15)); // touching the bottom must not drop the level
        Assert.Equal(0.75f, _app.Get(ParamId.GroupLevel2));
        Drag(0, f, new(f.X, f.Y + 80));
        Assert.InRange(_app.Get(ParamId.GroupLevel2), 0.3f, 0.7f);
        Assert.Equal(0.75f, _app.Get(ParamId.GroupLevel1));
        Tap("GroupMute2"); Tap("GroupSolo4");
        Assert.Equal((1, 1), (_app.Get(ParamId.GroupMute2), _app.Get(ParamId.GroupSolo4)));
        Tap("open:3");
        var k = Mid(Area("GroupReverb4"));
        Drag(0, k, new(k.X, k.Y - 60));
        Assert.True(_app.Get(ParamId.GroupReverb4) > 0.1f);
    }

    [Fact]
    public void InstrumentsMoveBetweenNamedGroupsAndKeepTheirOwnLevel()
    {
        Go(7, 2);
        Tap("group:4");
        _typed = "  Low end\n";
        Tap("rename"); Tap("TrackGroup1"); Tap((ParamId.TrackGroup1 + Mix.Lines).ToString());
        Assert.Equal("Low end", _app.Patch.GroupNames[4]);
        Assert.Equal([0, Mix.Lines], Enumerable.Range(0, Mix.Tracks).Where(t => Mix.GroupOf(_app.Patch, t) == 4));
        float before = _app.Get(ParamId.DrumLevel1);
        var k = Mid(Area("TrackGroup1"));
        Drag(0, k, new(k.X - 60, k.Y));
        Assert.InRange(_app.Get(ParamId.DrumLevel1), before - 0.35f, before - 0.15f);
        Assert.Equal(4, _app.Get(ParamId.TrackGroup1));
        Tap("undo"); Tap("undo"); Tap("undo"); Tap("undo");
        Assert.Equal("Group 5", _app.Patch.GroupNames[4]);
        Assert.Equal(0, Mix.Members(_app.Patch, 4));
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(914, 411)] [InlineData(640, 360)]
    public void KeysAreChosenAndEveryPadStaysInThem(float w, float h)
    {
        (_w, _h) = (w, h);
        Go(6, 0);
        Assert.Equal(0, _app.ActiveScale);
        Tap("key"); Tap("root:9"); Tap("scale:2");
        Assert.Equal((9, 2), (_app.Get(ParamId.ScaleRoot), _app.ActiveScale));
        Drag(0, Mid(Area("scale:2")), new(w / 2, 0)); // the list scrolls
        Assert.Equal(2, _app.ActiveScale);
        Tap("surprise");
        Assert.True(_app.ActiveScale > 1);
        _ui.Back();
        _app.Set(ParamId.KeyTarget, 4);
        for (int scale = 2; scale < Scales.All.Length; scale++)
        {
            _app.Set(ParamId.Scale, scale);
            Frame();
            var r = Area("keys");
            for (int i = 0; i < 40; i++)
            {
                _ui.Touch.Down(0, new(r.Left + r.Width * (i % 8 + 0.5f) / 8, r.Top + r.Height * (i / 8 + 0.5f) / 5));
                Assert.Equal(_app.InKey(_app.Note), _app.Note);
                _ui.Touch.Up(0, default);
            }
        }
        Tap("in-key");
        Assert.Equal(0, _app.ActiveScale);
        Assert.Equal(Scales.All.Length - 1, _app.Get(ParamId.Scale)); // remembered for later
        Tap("in-key");
        Assert.Equal(Scales.All.Length - 1, _app.ActiveScale);
    }

    [Fact]
    public void RandomChangesOnlyTheLineOnScreen()
    {
        _app.Set(ParamId.Scale, 19); _app.Set(ParamId.ScaleRoot, 2);
        Go(3, 1);
        Tap("random-line");
        Assert.NotEqual(new Pattern().LineText(1), _app.EditPattern.LineText(1));
        Assert.Equal(new Pattern().LineText(0), _app.EditPattern.LineText(0));
        Tap("random-all");
        Assert.NotEqual(new Pattern().LineText(2), _app.EditPattern.LineText(2));
        Tap("undo"); Tap("undo");
        Assert.Equal(new Pattern().LineText(1), _app.EditPattern.LineText(1));
        Go(1, 1);
        Tap("random-steps");
        Assert.Equal(1, _app.Get(ParamId.SeqOn));
        Tap("undo");
        Assert.Equal(12, _app.Get(ParamId.Step3));
        Assert.Equal(0, _app.Get(ParamId.SeqOn));
    }

    // ---- Updates --------------------------------------------------------------------------------------------

    private sealed class Web(string release, byte[] apk, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop)
        {
            Asked.Add(r);
            bool api = r.RequestUri!.Host == "api.github.com";
            return Task.FromResult(new HttpResponseMessage(api ? status : HttpStatusCode.OK) { Content = api ? new StringContent(release) : new ByteArrayContent(apk) });
        }
    }

    private static string Release(string tag, byte[] apk, string? digest = null, string url = "https://github.com/doator27/DroneSynthApp/releases/download/x/DroneSynth-android.apk") =>
        $$"""{"tag_name":"{{tag}}","assets":[{"name":"other.zip","size":1,"browser_download_url":"x"},{"name":"DroneSynth-android.apk","size":{{apk.Length}},"digest":{{(digest is null ? "null" : $"\"sha256:{digest}\"")}},"browser_download_url":"{{url}}"}]}""";

    [Theory]
    [InlineData("v0.10.0", "0.9.1", true)] [InlineData("v0.2.0", "0.2.0", false)] [InlineData("0.1.0", "0.2.0", false)] [InlineData("nonsense", "0.1.0", false)]
    public void ComparesVersions(string a, string b, bool newer) => Assert.Equal(newer, Updates.IsNewer(a, b));

    [Fact]
    public async Task DownloadsAndHandsOverANewVersion()
    {
        byte[] apk = RandomNumberGenerator.GetBytes(200_000);
        var web = new Web(Release("v0.2.0", apk, Convert.ToHexString(SHA256.HashData(apk)).ToLowerInvariant()), apk);
        byte[]? installed = null;
        var u = new Updates(new HttpClient(web), "0.1.0", _dir, f => installed = File.ReadAllBytes(f));
        await u.Check();
        Assert.Equal((UpdateState.Available, "0.2.0"), (u.State, u.NewVersion));
        Assert.Equal("DroneSynth", web.Asked[0].Headers.UserAgent.ToString()); // says nothing about the user
        await u.Download();
        Assert.Equal(UpdateState.Installing, u.State);
        Assert.Equal(apk, installed);
    }

    [Fact]
    public async Task RefusesDamagedShortOrForeignDownloads()
    {
        byte[] apk = new byte[5000];
        async Task<Updates> Try(string release, byte[] sent)
        {
            var u = new Updates(new HttpClient(new Web(release, sent)), "0.1.0", _dir, _ => Assert.Fail("installed"));
            await u.Check();
            await u.Download();
            return u;
        }
        Assert.Contains("damaged", (await Try(Release("v1.0.0", apk, new string('a', 64)), apk)).Problem);
        Assert.Contains("incomplete", (await Try(Release("v1.0.0", apk), new byte[100])).Problem);
        Assert.Contains("incomplete", (await Try(Release("v1.0.0", apk), new byte[90_000])).Problem);
        Assert.Contains("no Android download", (await Try(Release("v1.0.0", apk, url: "https://example.com/DroneSynth-android.apk"), apk)).Problem);
    }

    [Fact]
    public async Task ExplainsWhenThereIsNothingToFind()
    {
        async Task<Updates> Check(string text, HttpStatusCode status) { var u = new Updates(new HttpClient(new Web(text, [], status)), "0.1.0", _dir, _ => { }); await u.Check(); return u; }
        Assert.Contains("private", (await Check("", HttpStatusCode.NotFound)).Problem);
        Assert.Equal(UpdateState.Failed, (await Check("not json", HttpStatusCode.OK)).State);
        Assert.Equal(UpdateState.Failed, (await Check("{}", HttpStatusCode.Forbidden)).State);
        Assert.Equal(UpdateState.UpToDate, (await Check(Release("v0.1.0", []), HttpStatusCode.OK)).State);
    }
}
