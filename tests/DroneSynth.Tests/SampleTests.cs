using System.IO.Compression;
using DroneSynth.Core;

namespace DroneSynth.Tests;

public class SampleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly PresetStore _store;
    private readonly Controller _app;
    public SampleTests() { Directory.CreateDirectory(_dir); _store = new(Path.Combine(_dir, "app")); _app = new(new SynthEngine(), _store); }
    public void Dispose() { _app.Dispose(); Directory.Delete(_dir, true); }

    private static Sample Tone(string name, float hz, float seconds = 0.5f, int rate = 44100, float level = 0.5f)
    {
        var d = new float[(int)(seconds * rate) * 2];
        for (int i = 0; i < d.Length / 2; i++) d[i * 2] = d[i * 2 + 1] = level * (MathF.Sin(2 * MathF.PI * hz * i / rate) + 0.4f * MathF.Sin(4 * MathF.PI * hz * i / rate));
        return new(name, d, rate);
    }
    private static byte[] Wav(float hz = 200)
    {
        string f = Path.GetTempFileName();
        WavFile.Write(f, Tone("x", hz, 0.1f));
        var b = File.ReadAllBytes(f);
        File.Delete(f);
        return b;
    }
    private string Pack(string name, params (string Name, byte[] Data)[] files)
    {
        string path = Path.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (n, d) in files) { using var s = zip.CreateEntry(n).Open(); s.Write(d); }
        return path;
    }
    private float[] Hear(float seconds, Action<Patch>? set = null)
    {
        foreach (var id in new[] { ParamId.Volume1, ParamId.Volume2, ParamId.ReverbMix, ParamId.DelayMix, ParamId.Analog, ParamId.DrumReverb, ParamId.LineEcho1, ParamId.LineReverb1, ParamId.LineEcho2, ParamId.LineReverb2, ParamId.Evolve }) _app.Set(id, 0);
        set?.Invoke(_app.Patch);
        foreach (var p in Params.All) _app.Engine.SetParam(p.Id, _app.Patch[p.Id]);
        return Run(seconds);
    }
    private float[] Run(float seconds)
    {
        var b = new float[960];
        var all = new List<float>();
        while (all.Count < seconds * 48000) { _app.Engine.Process(b); for (int i = 0; i < b.Length; i += 2) all.Add(b[i]); }
        return [.. all];
    }
    private static float Loud(IEnumerable<float> x) => MathF.Sqrt(x.Average(v => v * v));
    private static int Note(float[] x, int from) { var d = new float[(x.Length - from) * 2]; for (int i = from; i < x.Length; i++) d[(i - from) * 2] = d[(i - from) * 2 + 1] = x[i]; return RootNote.Listen(new("x", d, 48000)); }

    [Fact]
    public void APackIsBroughtInSafely()
    {
        string zip = Pack("Dusty Drums (Vol. 1).zip", ("Dusty/Kicks/01.wav", Wav()), ("Dusty/Kicks/02.wav", Wav()), ("Dusty/Snares/Fat Snare.wav", Wav()), ("Dusty/Other/Fat Snare.wav", Wav()),
            ("../../../evil.wav", Wav()), ("__MACOSX/Dusty/Kicks/._01.wav", [1, 2]), ("Dusty/._02.wav", [1]), ("Dusty/License.pdf", [1]), ("Dusty/Kicks/broken.wav", [1, 2, 3]), ("con.wav", Wav()),
            ("Extra.zip", File.ReadAllBytes(Pack("inner.zip", ("OH 1.wav", Wav())))));
        var import = new SampleImport(_store);
        string said = import.Run([zip]);
        Assert.Contains("Added 7 sounds in Dusty Drums (Vol 1)", said);
        Assert.Contains("1 couldn't be read: broken.wav", said);
        Assert.Equal(["Fat Snare", "Fat Snare 2", "Kicks 01", "Kicks 02", "OH 1", "con_", "evil"], _store.Samples("Dusty Drums (Vol 1)").Select(SampleName.Short).Order(StringComparer.Ordinal));
        Assert.Equal(("Dusty Drums (Vol 1)", 7), Assert.Single(_store.Packs()));
        Assert.All(Directory.GetFiles(_dir, "*.wav", SearchOption.AllDirectories), f => Assert.StartsWith(Path.Combine(_store.SamplesFolder, "Dusty Drums (Vol 1)"), f));
        Assert.False(Directory.Exists(Path.Combine(_store.Root, "importing")));
        Assert.StartsWith("You already have these", new SampleImport(_store).Run([zip]));
        Assert.Equal(7, _store.Packs()[0].Count);

        // Files as they are, a folder, and what can't be used.
        string folder = Path.Combine(_dir, "My sounds");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "Zap!.wav"), Wav());
        string mp3 = Path.Combine(_dir, "voice.mp3"), rar = Path.Combine(_dir, "pack.rar");
        File.WriteAllBytes(mp3, [1]); File.WriteAllBytes(rar, [1]);
        Assert.Contains("Added 1 sound in My sounds", new SampleImport(_store).Run([folder]));
        Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "Zap!.wav")), File.ReadAllBytes(Path.Combine(_store.SamplesFolder, "My sounds", "Zap.wav"))); // untouched
        Assert.Contains("Convert it to WAV", new SampleImport(_store).Run([mp3]));
        Assert.Contains("unpacked first", new SampleImport(_store).Run([rar]));
        Assert.Contains("Kontakt", new SampleImport(_store).Run([Pack("k.zip", ("a.nki", [1]))]));
        Assert.Equal("Added 1 sound", new SampleImport(_store, _ => Tone("v", 300)).Run([mp3]));
        Assert.Equal(["voice"], _store.Samples());
        File.WriteAllBytes(Path.Combine(_dir, "bad.zip"), [1, 2, 3]);
        Assert.StartsWith("No sounds were added", new SampleImport(_store).Run([Path.Combine(_dir, "bad.zip")]));
        Assert.Throws<ArgumentException>(() => _store.DeletePack(".."));
        Assert.ThrowsAny<Exception>(() => _store.LoadSample("../last-session"));
        _store.DeletePack("My sounds");
        Assert.Single(_store.Packs());
    }

    [Theory]
    [InlineData("Kick 01", Groove.Kick)] [InlineData("BD_808", Groove.Kick)] [InlineData("TR808BassDrum", Groove.Kick)] [InlineData("SD-909", Groove.Snare)] [InlineData("Snare_Tight", Groove.Snare)]
    [InlineData("Rimshot 2", Groove.Rim)] [InlineData("CH_1", Groove.Hat)] [InlineData("ClosedHat01", Groove.Hat)] [InlineData("Closed Hi-Hat", Groove.Hat)] [InlineData("HiHat 3", Groove.Hat)] [InlineData("Hat", Groove.Hat)]
    [InlineData("Open Hat 4", Groove.OpenHat)] [InlineData("OH01", Groove.OpenHat)] [InlineData("Hihat Open", Groove.OpenHat)] [InlineData("HiHats Open 1", Groove.OpenHat)] [InlineData("Hi-Hat Pedal", Groove.Pedal)] [InlineData("Pedal Hat", Groove.Pedal)]
    [InlineData("Floor Tom", Groove.LowTom)] [InlineData("Tom Hi 2", Groove.HighTom)] [InlineData("Tom", Groove.Tom)] [InlineData("Crash 16in", Groove.Crash)] [InlineData("Ride Bell", Groove.Ride)] [InlineData("Cowbell", Groove.Bell)]
    [InlineData("Clap", Groove.Clap)] [InlineData("Finger Snap", Groove.Clap)] [InlineData("Shaker", SampleName.Percussion)] [InlineData("Drum Loop Kick 120bpm", -1)] [InlineData("Rhodes C3", -1)] [InlineData("What a chord", -1)]
    public void DrumsAreKnownByName(string name, int drum) => Assert.Equal(drum, SampleName.DrumOf("Hat Pack/" + name));

    [Fact]
    public void AKitIsMadeSavedAndUsedAgain()
    {
        new SampleImport(_store).Run([Pack("Box.zip", ("Kick 1.wav", Wav()), ("Kick 2.wav", Wav()), ("Snare.wav", Wav()), ("OH.wav", Wav()), ("CH.wav", Wav()), ("Shaker.wav", Wav()), ("Conga.wav", Wav()), ("Pad C3.wav", Wav()))]);
        Assert.Equal(6, _app.KitFrom("Box"));
        Assert.StartsWith("Box/Kick", _app.Patch.SoundOf(Groove.Kick));
        Assert.Null(_app.Patch.SoundOf(Groove.Crash));
        Assert.NotNull(_app.Patch.Samples[1]);
        Assert.Equal(0.5f, _app.Get(ParamId.DrumTune1 + Groove.Snare));
        _app.Set(ParamId.DrumTune1 + Groove.Snare, 0.6f);
        Assert.True(_app.SaveKit("Boxy"));
        string made = _app.Patch.ToJson();

        // A built-in kit takes over all the drums, and one drum's sound only that one.
        _app.Use(Tones.ForDrum(Groove.Snare)[0]);
        Assert.Null(_app.Patch.SoundOf(Groove.Snare));
        Assert.NotNull(_app.Patch.SoundOf(Groove.Kick));
        _app.Use(Tones.Kits[1]);
        Assert.All(Enumerable.Range(0, Groove.DrumCount), d => Assert.Null(_app.Patch.SoundOf(d)));
        Assert.False(_store.LoadKit("Boxy").Matches(_app.Patch));
        _app.LoadKit("Boxy");
        Assert.True(_store.LoadKit("Boxy").Matches(_app.Patch));
        Assert.Equal(made, _app.Patch.ToJson());
        _app.Undo();
        Assert.Null(_app.Patch.SoundOf(Groove.Kick));

        // Kept with the preset, and in undo and copies.
        var again = Patch.FromJson(made);
        Assert.Equal("Box/Snare", again.SoundOf(Groove.Snare));
        Assert.Equal("Box/Snare", again.Clone().SoundOf(Groove.Snare));
        Assert.Null(Patch.FromJson("{}").SoundOf(Groove.Snare));
    }

    [Fact]
    public void DrumsPlayTheirSamplesAndTheHatStillCloses()
    {
        _store.SaveSample(Tone("low", 220, 1));
        _app.UseSample(Groove.Snare, "low");
        _app.UseSample(Groove.OpenHat, "low");
        Hear(0.2f);
        _app.Engine.Groove.Audition(Groove.Snare);
        var x = Run(0.5f);
        Assert.Equal(57, Note(x, 4800));
        _app.Set(ParamId.DrumTune1 + Groove.Snare, 0.75f); // an octave up
        Run(1); _app.Engine.Groove.Audition(Groove.Snare);
        Assert.Equal(69, Note(Run(0.4f), 4800));
        Run(1);
        _app.Engine.Groove.Audition(Groove.OpenHat);
        Assert.True(Loud(Run(0.2f)) > 0.02f);
        _app.Set(ParamId.DrumLevel1 + Groove.Pedal, 0);
        Run(0.05f);
        _app.Engine.Groove.Audition(Groove.OpenHat); Run(0.05f);
        _app.Engine.Groove.Audition(Groove.Pedal); Run(0.05f);
        Assert.True(Loud(Run(0.1f)) < 1e-4f);
    }

    [Theory]
    [InlineData(48)] [InlineData(60)] [InlineData(67)]
    public void ALinePlaysASampleInTuneAndHoldsIt(int note)
    {
        var s = Tone("Keys", Scales.MidiHz(57), 0.6f);
        _store.SaveSample(SampleEdit.Loop(s, 8820, 22050));
        _app.UseSample(Mix.Lines + 1, "Keys");
        Hear(0.1f);
        _app.Engine.Groove.Key(1, note, true);
        var x = Run(3);
        Assert.Equal(note, Note(x[^24000..], 0));
        Assert.True(Loud(x[^4800..]) > 0.02f); // long past the end of the recording
        _app.Engine.Groove.Key(1, note, false);
        Run(1);
        Assert.True(Loud(Run(0.2f)) < 1e-3f);
        for (int i = 9600; i < x.Length; i++) Assert.True(MathF.Abs(x[i] - x[i - 1]) < 0.08f, $"clicks at {i}: {x[i - 1]} {x[i]}");
    }

    [Fact]
    public void ADroneGoesRoundASampleAtItsOwnPitchAndCanBeSwitchedOff()
    {
        _store.SaveSample(Tone("Bowl", Scales.MidiHz(50), 1));
        Hear(0.1f);
        _app.UseSample(Mix.Drones, "Bowl");
        _app.Set(ParamId.Volume1, 0.6f);
        Run(0.3f);
        var x = Run(3);
        Assert.Equal(50, Note(x[^24000..], 0));
        for (int at = 0; at + 4800 < x.Length; at += 4800) Assert.True(Loud(x[at..(at + 4800)]) > 0.02f, $"silent at {at}");
        _app.Set(ParamId.DroneOn1, 1);
        Run(0.2f);
        Assert.True(Loud(Run(0.2f)) < 1e-4f);
        _app.Set(ParamId.DroneOn1, 0);
        _app.ChooseWave(0, 3); // another wave takes the sample's place
        Assert.Null(_app.Patch.SoundOf(Mix.Drones));
        Run(0.2f);
        Assert.True(Loud(Run(0.2f)) > 0.01f);
    }

    [Fact]
    public void EndlessMusicLeavesSampledSoundsAlone()
    {
        _store.SaveSample(Tone("low", 220, 0.2f));
        _app.UseSample(Groove.Kick, "low");
        _app.UseSample(Mix.Lines, "low");
        _app.Set(ParamId.Endless, 1);
        _app.Set(ParamId.Play, 1);
        var x = Run(20);
        Assert.All(x, v => Assert.True(float.IsFinite(v)));
        Assert.Equal(0.5f, _app.Get(ParamId.DrumTune1));
    }

    [Theory]
    [InlineData("Rhodes F#3", 54)] [InlineData("Pad_Bb2_wet", 46)] [InlineData("C4", 60)] [InlineData("Bass", -1)] [InlineData("Kit A12", -1)]
    public void NotesAreReadFromNames(string name, int note) => Assert.Equal(note, RootNote.FromName(name));

    [Fact]
    public void TheNoteIsFoundByEarAndTheUsersChoiceWins()
    {
        foreach (int n in new[] { 28, 36, 45, 60, 69, 84 }) Assert.Equal(n, RootNote.Listen(Tone("x", Scales.MidiHz(n))));
        var r = new Random(1);
        Assert.Equal(-1, RootNote.Listen(new("noise", [.. Enumerable.Range(0, 48000).Select(_ => r.NextSingle() - 0.5f)], 48000)));
        Assert.Equal(48, RootNote.Of(Tone("Pad C2", Scales.MidiHz(48)))); // the maker calls middle C C3
        _store.SaveSample(Tone("Pad C2", Scales.MidiHz(48)) with { Root = 50, RootSure = true, LoopStart = 100, LoopEnd = 5000 });
        var s = _store.LoadSample("Pad C2");
        Assert.Equal((50, 100, 5000, 22050), (RootNote.Of(s), s.LoopStart, s.LoopEnd, s.Frames));
    }

    [Theory]
    [InlineData("NONE", 16)] [InlineData("NONE", 24)] [InlineData("sowt", 16)] [InlineData("fl32", 32)]
    public void AiffFilesAreRead(string kind, int bits)
    {
        string path = Path.Combine(_dir, "a.aif");
        using (var w = new BinaryWriter(File.Create(path)))
        {
            void Big(long v, int bytes) { for (int i = bytes - 1; i >= 0; i--) w.Write((byte)(v >> (8 * i))); }
            int n = 1000, size = n * bits / 8;
            w.Write("FORM"u8); Big(size + 100, 4); w.Write("AIFCCOMM"u8); Big(24, 4); Big(1, 2); Big(n, 4); Big(bits, 2);
            Big(0x400E, 2); Big(0xBB800000, 4); Big(0, 4); // 48000
            w.Write(System.Text.Encoding.ASCII.GetBytes(kind)); Big(0, 2);
            w.Write("SSND"u8); Big(size + 8, 4); Big(0, 8);
            for (int i = 0; i < n; i++)
                if (kind == "fl32") Big(BitConverter.SingleToInt32Bits(0.25f), 4);
                else if (kind == "sowt") w.Write((short)8192);
                else Big(1L << (bits - 3), bits / 8);
        }
        var s = WavFile.Read(path, "a");
        Assert.Equal((1000, 48000), (s.Frames, s.Rate));
        Assert.All(s.Data, v => Assert.Equal(0.25f, v, 4));
    }

    [Fact]
    public void EditingWorks()
    {
        var s = Tone("e", 200, 1, 48000, 0.2f);
        Array.Clear(s.Data, 0, 9600 * 2); // silent for a fifth of a second
        var cut = SampleEdit.CutSilence(s);
        Assert.InRange(cut.Frames, 38300, 38600);
        Assert.Equal(0.97f, SampleEdit.Loudest(s).Peak, 3);
        Assert.Equal(s.Data, SampleEdit.Reverse(SampleEdit.Reverse(s)).Data);
        var part = SampleEdit.Trim(SampleEdit.Loop(s, 10000, 20000), 12000, 30000);
        Assert.Equal((18000, 0, 8000, 0f), (part.Frames, part.LoopStart, part.LoopEnd, part.Data[0]));
        var faded = SampleEdit.Fade(cut, 0, cut.Frames, false);
        Assert.Equal(0f, faded.Data[^1]);
        Assert.Equal(cut.Data[0], faded.Data[0]);

        // A changed sample is heard at once wherever it is used.
        _store.SaveSample(s);
        _app.UseSample(Groove.Kick, "e");
        Hear(1.5f);
        Assert.True(_app.SaveSample(s with { Data = new float[2000] }));
        _app.Engine.Groove.Audition(Groove.Kick);
        Assert.True(Loud(Run(0.3f)) < 1e-5f);
        _app.Engine.Groove.Try(s);
        Assert.True(Loud(Run(0.6f)) > 0.02f);
        _app.Engine.Groove.Try(null);
        Run(0.1f);
        Assert.True(Loud(Run(0.1f)) < 1e-5f);
    }

    private sealed class Aux : IAuxInput { public bool Enabled { get; set; } public string? SetEnabled(bool on) { Enabled = on; return null; } }

    [Fact]
    public void TheMicrophoneIsRecordedButNotPlayed()
    {
        var aux = new Aux();
        using var app = new Controller(new SynthEngine(), _store, null, aux);
        foreach (var id in new[] { ParamId.Volume1, ParamId.Volume2, ParamId.ReverbMix, ParamId.DelayMix }) app.Set(id, 0);
        app.Set(ParamId.AuxLevel, 1);
        var b = new float[960];
        for (int i = 0; i < 100; i++) app.Engine.Process(b);
        Assert.True(app.StartMic() && aux.Enabled);
        var mic = new float[480];
        Array.Fill(mic, 0.3f);
        float heard = 0;
        for (int i = 0; i < 100; i++) { app.Engine.Process(b, mic); heard = Math.Max(heard, b.Max(MathF.Abs)); }
        Assert.True(heard < 0.01f, $"{heard}");
        var s = app.StopMic()!;
        Assert.Equal((48000, 0.3f, false), (s.Frames, s.Data[5000], aux.Enabled));
        Assert.True(app.SaveSample(s));
    }
}
