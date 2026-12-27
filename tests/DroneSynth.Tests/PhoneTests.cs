using System.Net;
using System.Security.Cryptography;
using DroneSynth.Core;
using DroneSynth.Phone;
using SkiaSharp;
using Xunit;

namespace DroneSynth.Tests;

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
        public void AskText(string title, string text, Action<string> done) { if (t._typed is not null) done(t._typed); }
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
            if (s == 1 && t == 0) { Tap("LfoSync"); Look(); }
            if (s == 2 && t < 2)
                foreach (string row in _ui.Touch.Zones.Select(z => z.Id).Where(i => i.StartsWith("row:")).ToList()) { Tap(row); Look(); }
            for (int g = 0; s == 6 && t == 1 && g < Mix.Groups; g++) { Tap($"group:{g}"); Look(); }
        }
        var named = new Dictionary<ParamId, string> { [ParamId.Play] = "play", [ParamId.Pattern] = "pattern", [ParamId.Scale] = "key", [ParamId.ScaleRoot] = "key", [ParamId.KeyLock] = "in-key" };
        Assert.Empty(Params.All.Where(p => !seen.Contains(named.GetValueOrDefault(p.Id, p.Id.ToString()))).Select(p => p.Id));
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
        Tap("LfoSync");
        Assert.Equal(0.4f, _app.Get(ParamId.LfoRate2)); // no jump
        var k = Mid(Area("LfoRate2"));
        Drag(0, k, new(k.X, k.Y - 40));
        Assert.True(_app.Get(ParamId.LfoRate2) > 0.45f && _app.Get(ParamId.LfoRate) == 0.4f);
        float own = _app.Get(ParamId.LfoRate2);
        Tap("LfoSync");
        Assert.Equal(0, _app.Get(ParamId.LfoSync));
        Tap("LfoSync");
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
        Go(5, 0);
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
    public void SongSlots()
    {
        Go(4, 0);
        Tap("slot:2"); Tap("slot-pattern:2"); Tap("slot-bars:3"); Tap("slot-parts:1"); Tap("Chain:4");
        Assert.Equal(new SongSlot(2, 8, Parts.Drums), _app.Patch.Groove.Song[2]);
        Assert.Equal(4, _app.Get(ParamId.Chain));
        Tap("slot-pattern:0");
        Assert.Equal(default, _app.Patch.Groove.Song[2]);
    }

    [Fact]
    public void MixerFadersMuteSoloAndEffects()
    {
        Go(6, 0);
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
        Go(6, 2);
        Tap("group:4");
        _typed = "  Low end\n";
        Tap("rename"); Tap("TrackGroup1"); Tap($"TrackGroup{Mix.Lines + 1}");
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
        Go(5, 0);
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
