using System.Text.Json;

namespace DroneSynth.Core;

/// <summary>Things remembered between runs that aren't part of a sound.</summary>
public sealed class AppSettings
{
    /// <summary>MIDI controller number to parameter name.</summary>
    public Dictionary<int, string> MidiMap { get; set; } = [];
    /// <summary>The style Random uses for the beat and each line, by name.</summary>
    public Dictionary<string, string> Styles { get; set; } = [];
    /// <summary>The user's own time signatures, such as "13/8".</summary>
    public List<string> Meters { get; set; } = [];
    public bool ShowCables { get; set; } = true;
    /// <summary>Phone: look for a newer version when the app opens, at most once a day.</summary>
    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }
    /// <summary>Phone: milliseconds Bluetooth headphones are later than they say.</summary>
    public int HeadphoneDelay { get; set; }
    /// <summary>The colours of the modern interface, by name.</summary>
    public string Theme { get; set; } = "Midnight";
    /// <summary>The background of the psychedelic themes moves.</summary>
    public bool ThemeMoves { get; set; } = true;
    /// <summary>Phone: the chosen visualizer, and whether they take turns.</summary>
    public string Visualizer { get; set; } = "Wave";
    public bool VisualizerChanges { get; set; }
    /// <summary>Computer: the text-mode front panel instead of the modern interface, and how large the modern one is drawn.</summary>
    public bool ClassicPanel { get; set; }
    public float Zoom { get; set; } = 1f;
}

/// <summary>Built-in sounds plus the user's presets, last session and settings on disk.</summary>
public sealed class PresetStore(string root)
{
    public string Root { get; } = root;
    public string RecordingsFolder => Path.Combine(Root, "recordings");
    public string SamplesFolder => Path.Combine(Root, "samples");
    private string PresetFolder => Path.Combine(Root, "presets");
    private string LastFile => Path.Combine(Root, "last-session.json");
    private string SettingsFile => Path.Combine(Root, "settings.json");

    public static string DefaultRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "DroneSynth");

    public IReadOnlyList<string> UserPresets() => Directory.Exists(PresetFolder)
        ? Directory.GetFiles(PresetFolder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
        : [];

    /// <summary>Keeps letters, digits, space, dash and underscore, so a name is always a safe file name.</summary>
    public static string CleanName(string name)
    {
        var s = new string(name.Where(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_').ToArray()).Trim();
        return s.Length > 24 ? s[..24].Trim() : s;
    }

    private string FileFor(string name) => Path.Combine(PresetFolder, $"{CleanName(name)}.json");
    public bool Exists(string name) => File.Exists(FileFor(name));
    public Patch LoadUser(string name) => Patch.FromJson(File.ReadAllText(FileFor(name)));
    public void DeleteUser(string name) => File.Delete(FileFor(name));
    public void SaveUser(Patch p)
    {
        if (CleanName(p.Name).Length == 0) throw new ArgumentException("A preset needs a name");
        WriteSafely(FileFor(p.Name), p.ToJson());
    }

    public void SaveSession(Patch p) => WriteSafely(LastFile, p.ToJson());
    public Patch? LoadSession()
    {
        try { return File.Exists(LastFile) ? Patch.FromJson(File.ReadAllText(LastFile)) : null; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Single samples, or those of a pack, with the pack in front of each name.</summary>
    public IReadOnlyList<string> Samples(string pack = "")
    {
        string folder = pack.Length == 0 ? SamplesFolder : PackFolder(pack);
        return Directory.Exists(folder)
            ? Directory.GetFiles(folder).Where(f => Path.GetExtension(f).Equals(".wav", StringComparison.OrdinalIgnoreCase))
                .Select(f => (pack.Length == 0 ? "" : pack + "/") + Path.GetFileNameWithoutExtension(f)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
            : [];
    }

    /// <summary>The packs, and how many samples each has.</summary>
    public IReadOnlyList<(string Name, int Count)> Packs() => Directory.Exists(SamplesFolder)
        ? Directory.GetDirectories(SamplesFolder).Select(d => Path.GetFileName(d)!).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Select(n => (n, Samples(n).Count)).ToList()
        : [];

    private string PackFolder(string pack) => pack is "." or ".." || pack.AsSpan().ContainsAny("/\\:") ? throw new ArgumentException("That isn't the name of a pack") : Path.Combine(SamplesFolder, pack);
    public void DeletePack(string pack) => Directory.Delete(PackFolder(pack), true);

    /// <summary>Where a new sample goes. Its name has to be clean, apart from the pack in front.</summary>
    public string NewSampleFile(string name)
    {
        string own = SampleName.Short(name), pack = SampleName.PackOf(name);
        if (own.Length == 0 || SampleName.Clean(own) != own || (pack.Length > 0 && !Directory.Exists(PackFolder(pack)) && SampleName.Clean(pack) != pack)) throw new ArgumentException("A sample needs a simple name");
        return Path.Combine(pack.Length > 0 ? PackFolder(pack) : SamplesFolder, own + ".wav");
    }
    /// <summary>Finds a sample by the name listed in the folder, so a preset can't point at files elsewhere.</summary>
    private string SampleFile(string name) => (SampleName.PackOf(name) is { Length: > 0 } pack ? PackFolder(pack) : SamplesFolder) is var folder && Directory.Exists(folder)
        && Directory.GetFiles(folder).FirstOrDefault(f => Path.GetFileNameWithoutExtension(f) == SampleName.Short(name)
            && Path.GetExtension(f).Equals(".wav", StringComparison.OrdinalIgnoreCase)) is { } file ? file : throw new FileNotFoundException($"{name} isn't in the samples folder");
    public Sample LoadSample(string name) => WavFile.Read(SampleFile(name), name);
    public void DeleteSample(string name) => File.Delete(SampleFile(name));
    public void SaveSample(Sample s)
    {
        string to = Has(s.Name) ? SampleFile(s.Name) : NewSampleFile(s.Name);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        WavFile.Write(to + ".tmp", s);
        File.Move(to + ".tmp", to, true);
    }
    public bool Has(string sample) => Samples(SampleName.PackOf(sample)).Contains(sample);
    /// <summary>A name like this one that isn't taken.</summary>
    public string FreeName(string name)
    {
        var taken = Samples(SampleName.PackOf(name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string free = name;
        for (int i = 2; taken.Contains(free); i++) free = $"{name} {i}";
        return free;
    }

    private string KitFolder => Path.Combine(Root, "kits");
    private string KitFile(string name) => Path.Combine(KitFolder, $"{CleanName(name)}.json");
    public IReadOnlyList<string> Kits() => Directory.Exists(KitFolder)
        ? Directory.GetFiles(KitFolder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
        : [];
    public bool KitExists(string name) => File.Exists(KitFile(name));
    public UserKit LoadKit(string name)
    {
        var kit = JsonSerializer.Deserialize<UserKit>(File.ReadAllText(KitFile(name))) ?? throw new JsonException("The kit is empty");
        return new(name, kit.Values ?? [], kit.Sounds ?? []);
    }
    public void DeleteKit(string name) => File.Delete(KitFile(name));
    public void SaveKit(UserKit kit)
    {
        if (CleanName(kit.Name).Length == 0) throw new ArgumentException("A kit needs a name");
        WriteSafely(KitFile(kit.Name), JsonSerializer.Serialize(kit));
    }

    private string ClipFolder => Path.Combine(Root, "clips");
    private string ClipFile(string name) => Path.Combine(ClipFolder, $"{CleanName(name)}.json");
    public IReadOnlyList<string> Clips() => Directory.Exists(ClipFolder)
        ? Directory.GetFiles(ClipFolder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList()
        : [];
    public bool ClipExists(string name) => File.Exists(ClipFile(name));
    public Clip LoadClip(string name) => Clip.FromJson(name, File.ReadAllText(ClipFile(name)));
    public void DeleteClip(string name) => File.Delete(ClipFile(name));
    public void SaveClip(string name, Clip c)
    {
        if (CleanName(name).Length == 0) throw new ArgumentException("A clip needs a name");
        WriteSafely(ClipFile(name), c.ToJson());
    }

    public void SaveSettings(AppSettings s) => WriteSafely(SettingsFile, JsonSerializer.Serialize(s));
    public AppSettings LoadSettings()
    {
        try { return File.Exists(SettingsFile) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFile)) ?? new() : new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>Writes beside the file then swaps it in, so an interrupted save can't leave half a file.</summary>
    private static void WriteSafely(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", text);
        File.Move(path + ".tmp", path, true);
    }

    public static IReadOnlyList<Patch> Factory { get; } = MakeFactory();

    private static Patch[] MakeFactory()
    {
        static float Hz(double f) => Params.ExpInverse((float)f, Params.PitchMin, Params.PitchMax);
        static float Cut(double f) => Params.ExpInverse((float)f, Params.CutoffMin, Params.CutoffMax);
        static float Rate(double f) => Params.ExpInverse((float)f, Params.RateMin, Params.RateMax);
        static Patch Make(string name, Action<Patch> edit) { var p = new Patch { Name = name }; edit(p); return p; }
        return
        [
            Make("INIT", _ => { }),
            Make("DEEP SPACE", p =>
            {
                p[ParamId.Pitch1] = Hz(36.7); p[ParamId.Pitch2] = Hz(55.1);
                p[ParamId.LfoRate] = Rate(0.05); p[ParamId.OscMix1] = 0.5f; p[ParamId.XWave2] = 0.6f;
                p[ParamId.Cutoff1] = Cut(260); p[ParamId.CutDepth1] = 0.8f; p[ParamId.Reso1] = 0.55f;
                p[ParamId.Cutoff2] = Cut(500); p[ParamId.CutDepth2] = 0.2f; p[ParamId.Reso2] = 0.5f;
                p[ParamId.DelayMix] = 0.35f; p[ParamId.DelayRepeats] = 0.65f; p[ParamId.ReverbMix] = 0.6f;
                p[ParamId.ReverbAlgo] = 6; p[ParamId.Evolve] = 0.3f;
            }),
            Make("CATHEDRAL FIFTHS", p =>
            {
                p[ParamId.Pitch1] = Hz(65.4); p[ParamId.Pitch2] = Hz(98.1); p[ParamId.XWave1] = 0.75f; p[ParamId.XWave2] = 0.7f;
                p[ParamId.LfoRate] = Rate(0.08); p[ParamId.CutDepth1] = 0.7f; p[ParamId.CutDepth2] = 0.7f;
                p[ParamId.Cutoff1] = Cut(900); p[ParamId.Cutoff2] = Cut(1200); p[ParamId.ReverbMix] = 0.65f; p[ParamId.ReverbAlgo] = 7;
            }),
            Make("ENGINE ROOM", p =>
            {
                p[ParamId.Pitch1] = Hz(41.2); p[ParamId.Pitch2] = Hz(41.5); p[ParamId.OscMix1] = 0.6f; p[ParamId.OscMix2] = 0.6f;
                p[ParamId.LfoWave1] = 7; p[ParamId.LfoWave2] = 6; p[ParamId.LfoRate] = Rate(1.1);
                p[ParamId.CutDepth1] = 0.75f; p[ParamId.CutDepth2] = 0.72f; p[ParamId.Cutoff1] = Cut(220); p[ParamId.Cutoff2] = Cut(300);
                p[ParamId.Volume1] = 0.9f; p[ParamId.Volume2] = 0.9f; p[ParamId.ReverbAlgo] = 2; p[ParamId.ReverbMix] = 0.3f;
            }),
            Make("SYNC SWEEP", p =>
            {
                p[ParamId.HardSync] = 1; p[ParamId.Pitch1] = Hz(55); p[ParamId.Pitch2] = Hz(190); p[ParamId.OscMix2] = 0;
                p[ParamId.OscDepth2] = 0.82f; p[ParamId.LfoRate] = Rate(0.12); p[ParamId.Volume1] = 0.35f;
                p[ParamId.Cutoff2] = Cut(5000); p[ParamId.DelayMix] = 0.3f;
            }),
            Make("PWM CHOIR", p =>
            {
                p[ParamId.XWave1] = 0; p[ParamId.XWave2] = 0; p[ParamId.OscMix1] = 0; p[ParamId.OscMix2] = 0.15f;
                p[ParamId.Pitch1] = Hz(110); p[ParamId.Pitch2] = Hz(165.3); p[ParamId.LfoRate] = Rate(0.4);
                p[ParamId.Cutoff1] = Cut(1500); p[ParamId.Cutoff2] = Cut(1800); p[ParamId.ReverbMix] = 0.5f; p[ParamId.ReverbAlgo] = 7;
                p.Connect(Jack.Wave1Out, Jack.Pwm1In, 0.8f); p.Connect(Jack.Wave2Out, Jack.Pwm2In, 0.8f);
            }),
            Make("WHISTLING FILTERS", p =>
            {
                p[ParamId.Volume1] = 0.45f; p[ParamId.Volume2] = 0.45f; p[ParamId.Reso1] = 1; p[ParamId.Reso2] = 1;
                p[ParamId.Cutoff1] = Cut(440); p[ParamId.Cutoff2] = Cut(660); p[ParamId.LfoWave1] = 7; p[ParamId.LfoWave2] = 6;
                p[ParamId.LfoRate] = Rate(0.2); p[ParamId.CutDepth1] = 0.7f; p[ParamId.CutDepth2] = 0.68f;
                p[ParamId.DelayMix] = 0.5f; p[ParamId.DelayRepeats] = 0.7f; p[ParamId.ReverbMix] = 0.5f;
            }),
            Make("DUB SIREN", p =>
            {
                p[ParamId.Pitch1] = Hz(330); p[ParamId.OscMix1] = 0; p[ParamId.XWave1] = 0; p[ParamId.OscDepth1] = 0.85f;
                p[ParamId.LfoWave1] = 2; p[ParamId.LfoRate] = Rate(2.2); p[ParamId.Volume2] = 0.4f; p[ParamId.Pitch2] = Hz(41);
                p[ParamId.DelayMix] = 0.5f; p[ParamId.DelayRepeats] = 0.8f; p[ParamId.DelayDepth] = 0.58f;
            }),
            Make("CROSS PATCH GRIND", p =>
            {
                p[ParamId.Pitch1] = Hz(49); p[ParamId.Pitch2] = Hz(73.6); p[ParamId.Cutoff1] = Cut(700); p[ParamId.Cutoff2] = Cut(400);
                p[ParamId.Reso1] = 0.7f; p[ParamId.Reso2] = 0.75f; p[ParamId.Volume1] = 0.88f;
                p.Connect(Jack.Drone2Out, Jack.Cutoff1In, 0.5f); p.Connect(Jack.Drone1Out, Jack.Pitch2In, 0.15f);
                p.Connect(Jack.Wave2Out, Jack.LfoRateIn, 0.4f);
            }),
            Make("SLOW TIDE", p =>
            {
                p[ParamId.PitchLink] = 1; p[ParamId.Pitch1] = Hz(43.65); p[ParamId.Pitch2] = 0.671f; // an octave up
                p[ParamId.XWave1] = 0.5f; p[ParamId.XWave2] = 0.5f; p[ParamId.LfoRate] = Rate(0.02);
                p[ParamId.OscDest1] = 1; p[ParamId.OscDest2] = 1; p[ParamId.OscDepth1] = 0.85f; p[ParamId.OscDepth2] = 0.15f;
                p[ParamId.Evolve] = 0.6f; p[ParamId.EvolveSpeed] = 0.2f; p[ParamId.ReverbMix] = 0.55f; p[ParamId.ReverbAlgo] = 6;
            }),
            Make("SLOW PROCESSION", p =>
            {
                p[ParamId.Pitch1] = Hz(73.4); p[ParamId.Pitch2] = Hz(110); p[ParamId.XWave1] = 0.7f; p[ParamId.XWave2] = 0.6f;
                p[ParamId.Scale] = 3; p[ParamId.ScaleRoot] = 2; p[ParamId.Glide] = 0.6f;
                p[ParamId.SeqOn] = 1; p[ParamId.SeqSteps] = 3; p[ParamId.SeqRate] = 0.65f;
                p[ParamId.Step2] = 9; p[ParamId.Step3] = 15; p[ParamId.Step4] = 10; // 0, -3, +3, -2
                p[ParamId.CutDepth1] = 0.7f; p[ParamId.CutDepth2] = 0.3f; p[ParamId.ReverbMix] = 0.55f; p[ParamId.ReverbAlgo] = 6;
            }),
            Make("WEATHER", p =>
            {
                p[ParamId.Pitch1] = Hz(55); p[ParamId.Pitch2] = Hz(82.4); p[ParamId.LfoRate] = Rate(0.15);
                p[ParamId.Reso1] = 0.75f; p[ParamId.Reso2] = 0.7f; p[ParamId.Cutoff1] = Cut(500); p[ParamId.Cutoff2] = Cut(800);
                p[ParamId.DelayMix] = 0.4f; p[ParamId.DelayRepeats] = 0.6f; p[ParamId.ReverbMix] = 0.5f;
                p.Connect(Jack.DriftOut, Jack.Cutoff1In, 0.45f); p.Connect(Jack.RandomOut, Jack.Cutoff2In, 0.35f);
                p.Connect(Jack.DriftOut, Jack.Pwm2In, 0.7f);
            }),
            Make("NIGHT TRAIN", p =>
            {
                p[ParamId.Pitch1] = Hz(55); p[ParamId.Pitch2] = Hz(82.4); p[ParamId.Cutoff1] = Cut(350); p[ParamId.Cutoff2] = Cut(600);
                p[ParamId.CutDepth1] = 0.7f; p[ParamId.LfoRate] = Rate(0.07); p[ParamId.ReverbMix] = 0.5f; p[ParamId.ReverbAlgo] = 6;
                p[ParamId.Volume1] = 0.5f; p[ParamId.Volume2] = 0.45f; p[ParamId.Pump] = 0.6f;
                p[ParamId.Scale] = 3; p[ParamId.ScaleRoot] = 9; p[ParamId.Tempo] = 112 - 40; p[ParamId.Chain] = 4; p[ParamId.Play] = 1;
                p.Groove.SongText = "A2 B2 A2 B4 A1:Drums B1:Drones B2:Lines";
                foreach (int i in new[] { 0, 1 })
                    p.Groove[i].Drum(0, "X...x...X...x...").Drum(2, "....x.......x...").Drum(3, "..x...x...x...x.").Drum(6, i == 0 ? "...?......?....." : "...x..x...?..x..")
                        .Line(0, i == 0 ? "- - 33 33 - - 33 45~ - - 33 33 - - 31 33~" : "- - 29 29 - - 29 41~ - - 31 31 - - 31 43~")
                        .Line(2, i == 0 ? "57 - - - - - - - - - - 57 - - - -" : "53 - - - - - - - 55 - - - - - - -");
                p.Groove[1].Line(1, "- - - - 76 - - 72 - - 74 - - - 69 -");
            }),
            Make("DUB TEMPLE", p =>
            {
                p[ParamId.Pitch1] = Hz(36.7); p[ParamId.Pitch2] = Hz(73.4); p[ParamId.OscMix1] = 0.5f; p[ParamId.Cutoff1] = Cut(220); p[ParamId.Cutoff2] = Cut(450);
                p[ParamId.Volume1] = 0.5f; p[ParamId.Volume2] = 0.45f; p[ParamId.ReverbMix] = 0.55f; p[ParamId.ReverbAlgo] = 6; p[ParamId.Evolve] = 0.3f;
                p[ParamId.Scale] = 3; p[ParamId.ScaleRoot] = 2; p[ParamId.Tempo] = 72 - 40; p[ParamId.Swing] = 0.25f; p[ParamId.Play] = 1;
                p[ParamId.DrumReverb] = 0.5f; p[ParamId.EchoRepeats] = 0.75f; p[ParamId.LineEcho3] = 0.8f; p[ParamId.LineDecay3] = 0.35f; p[ParamId.LineAttack3] = 0.05f;
                p[ParamId.LineWave1] = 0.5f; p[ParamId.LineDecay1] = 0.6f;
                p.Groove[0].Drum(0, "x.......X.......").Drum(1, "........X......?").Drum(3, "x.xxx.x.x.x?x.x.").Drum(6, "...x......x..?..").Drum(5, "..............?.")
                    .Line(0, "38! - - 38 - - 41 - 38 - 36~ - 33 - 36 -").Line(2, "- - - - 62 - - - - - - - 62 - - -");
            }),
            Make("GLASS CLOCK", p =>
            {
                p[ParamId.Pitch1] = Hz(65.4); p[ParamId.Pitch2] = Hz(98); p[ParamId.XWave1] = 0.5f; p[ParamId.XWave2] = 0.5f;
                p[ParamId.Volume1] = 0.45f; p[ParamId.Volume2] = 0.45f; p[ParamId.ReverbMix] = 0.6f; p[ParamId.ReverbAlgo] = 7;
                p[ParamId.Scale] = 2; p[ParamId.Tempo] = 96 - 40; p[ParamId.Play] = 1; p[ParamId.DroneSync] = 3;
                p[ParamId.SeqOn] = 1; p[ParamId.Step2] = 9; p[ParamId.Step3] = 17; p[ParamId.Step4] = 7; p[ParamId.Glide] = 0.5f;
                p[ParamId.LineWave2] = 0.5f; p[ParamId.LineDecay2] = 0.5f; p[ParamId.LineEcho2] = 0.6f; p[ParamId.LineReverb2] = 0.5f; p[ParamId.EchoRepeats] = 0.6f;
                p.Groove[0].Drum(6, "x..?..x...?.x...").Drum(7, "........?.......").Drum(3, "..?...x...?...x.")
                    .Line(1, "72 - 79 - 76 - 84! - 83 - 79 - 74 - 76 -");
            }),
            Make("BROKEN MACHINE", p =>
            {
                p[ParamId.Pitch1] = Hz(41.2); p[ParamId.Pitch2] = Hz(61.7); p[ParamId.Volume1] = 0.8f; p[ParamId.Volume2] = 0.5f; p[ParamId.Cutoff1] = Cut(300);
                p[ParamId.Reso1] = 0.6f; p[ParamId.ReverbMix] = 0.35f; p[ParamId.ReverbAlgo] = 2; p[ParamId.Pump] = 0.8f; p[ParamId.Tempo] = 132 - 40; p[ParamId.Play] = 1;
                p[ParamId.LineReso1] = 0.8f; p[ParamId.LineEnv1] = 0.65f; p[ParamId.LineDecay1] = 0.3f; p[ParamId.LineCutoff1] = 0.38f; p[ParamId.LineEcho1] = 0.2f;
                p.Connect(Jack.KickOut, Jack.Cutoff1In, 0.5f); p.Connect(Jack.BassOut, Jack.Pitch2In, 1f);
                p.Groove[0].Drum(0, "X..x..x...x..?..").Drum(1, "....X..?.x..X..?").Drum(3, "xxXxxx?xxxXx?xxx").Drum(4, "......x.......x.").Drum(5, "..........?..x..").Drum(7, "...?.......x....")
                    .Line(0, "28! 28 40~ 28 - 31 28! 43~ 28 - 28 34! 33~ 28 40 26");
            }),
        ];
    }
}
