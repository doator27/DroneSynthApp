using System.IO.Compression;
using System.Text.RegularExpressions;

namespace DroneSynth.Core;

/// <summary>Brings sounds from elsewhere into the samples folder: single files, folders and zipped packs.</summary>
/// <param name="decode">Reads kinds of files this app can't by itself, such as MP3, where the system knows how; null or an empty answer where it doesn't.</param>
public sealed class SampleImport(PresetStore store, Func<string, Sample?>? decode = null)
{
    private const int MostFiles = 5000;
    private const long MostBytes = 200_000_000;
    private static readonly string[] Own = [".wav", ".wave", ".aif", ".aiff", ".aifc"], Others = [".mp3", ".flac", ".ogg", ".oga", ".opus", ".m4a", ".aac", ".mp4", ".3gp", ".amr", ".wma"];

    private int _added, _there, _failed;
    private string? _problem;
    private readonly HashSet<string> _written = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>How many are in so far. May be read while it runs.</summary>
    public int Added => Volatile.Read(ref _added);
    /// <summary>The pack or sample to show afterwards.</summary>
    public string? Pack { get; private set; }
    public string? Last { get; private set; }

    /// <summary>Takes in everything given and says how it went. Slow for a large pack, so not for the thread that draws.</summary>
    public string Run(IEnumerable<string> paths)
    {
        string temp = Path.Combine(store.Root, "importing");
        try
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true); // left by one that was interrupted
            Directory.CreateDirectory(temp);
            foreach (string path in paths)
            {
                if (Directory.Exists(path)) Folder(path, temp);
                else if (Is(path, ".zip")) Zip(path, SampleName.Clean(Path.GetFileNameWithoutExtension(path)), temp, 0);
                else if (Is(path, ".rar", ".7z")) _problem ??= $"{Path.GetFileName(path)} has to be unpacked first; only ZIP can be opened here";
                else if (Known(path)) File(path, "", Path.GetFileName(path), "", temp);
                else _problem ??= $"{Path.GetFileName(path)} isn't a sound or a ZIP file";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException) { _problem = e.Message; }
        finally { try { Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        string said = _added > 0 ? $"Added {_added} sound{(_added == 1 ? "" : "s")}" + (Pack is null ? "" : $" in {Pack}")
            : _there > 0 ? "You already have these" : "No sounds were added";
        if (_added > 0 && _there > 0) said += $". {_there} were there already";
        if (_failed > 0) said += $". {_failed} couldn't be read";
        if (_problem is not null) said += $": {_problem}";
        else if (_added + _there + _failed == 0) said += ". There are no WAV, AIFF or other sound files in it. Packs made only for Kontakt or another sampler can't be opened";
        return said;
    }

    private static bool Is(string path, params string[] kinds) => kinds.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    private static bool Known(string path) => (Is(path, Own) || Is(path, Others)) && !Path.GetFileName(path).StartsWith("._", StringComparison.Ordinal); // those are a Mac's notes

    private void Folder(string folder, string temp)
    {
        string pack = SampleName.Clean(Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))));
        foreach (string f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => Known(f)).Order(StringComparer.OrdinalIgnoreCase).Take(MostFiles))
            File(f, pack, Path.GetFileName(f), Path.GetFileName(Path.GetDirectoryName(f)!), temp);
    }

    private void Zip(string path, string pack, string temp, int depth)
    {
        using var zip = ZipFile.OpenRead(path);
        foreach (var entry in zip.Entries.OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase))
        {
            if (_written.Count + _there >= MostFiles) { _problem ??= $"only the first {MostFiles} were taken"; return; }
            string name = entry.FullName.Replace('\\', '/');
            bool inner = depth == 0 && Is(name, ".zip");
            if (name.Contains("__MACOSX/") || !(inner || Known(name))) continue;
            string[] parts = name.Split('/');
            // Names inside a ZIP aren't used as places to write to.
            string to = Path.Combine(temp, $"{depth}{Path.GetExtension(name).ToLowerInvariant()}");
            try
            {
                using (var from = entry.Open())
                using (var file = System.IO.File.Create(to))
                {
                    var part = new byte[81920];
                    long all = 0;
                    for (int n; (n = from.Read(part)) > 0; file.Write(part, 0, n))
                        if ((all += n) > MostBytes * (inner ? 10 : 1)) throw new InvalidDataException("it is too large");
                }
            }
            catch (InvalidDataException e) { Failed(name, e.Message); continue; }
            if (inner) Zip(to, pack, temp, 1);
            else File(to, pack, parts[^1], parts.Length > 1 ? parts[^2] : "", temp);
        }
    }

    private void File(string path, string pack, string file, string folder, string temp)
    {
        string own = SampleName.Clean(Path.GetFileNameWithoutExtension(file));
        // Some packs have Kicks/01.wav, which would tell nothing on its own.
        if (SampleName.DrumOf(own) < 0 && SampleName.DrumOf(folder) >= 0) own = SampleName.Clean($"{folder} {own}");
        string name = pack.Length > 0 ? $"{pack}/{own}" : own;
        for (int i = 2; _written.Contains(name); i++) name = $"{(pack.Length > 0 ? pack + "/" : "")}{own} {i}";
        if (pack.Length > 0) Pack = pack;
        if (System.IO.File.Exists(store.NewSampleFile(name))) { _there++; _written.Add(name); return; }
        try
        {
            if (new FileInfo(path).Length > MostBytes) throw new InvalidDataException("it is too large");
            Sample? sound = null;
            string? problem = null;
            bool wav = Is(path, ".wav", ".wave");
            if (Is(path, Own)) try { sound = WavFile.Read(path, name); } catch (InvalidDataException e) { problem = e.Message; }
            if (sound is null) (sound, wav) = (decode?.Invoke(path), false);
            if (sound is null) throw new InvalidDataException(problem ?? $"{Path.GetExtension(path)} files can't be read here. Convert it to WAV first");
            string to = store.NewSampleFile(name);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            // A WAV stays as it is, with all its bits. Written elsewhere first, so an interrupted import leaves no half files.
            string ready = Path.Combine(temp, "ready.wav");
            if (wav) System.IO.File.Copy(path, ready, true); else WavFile.Write(ready, sound with { Name = name });
            System.IO.File.Move(ready, to);
            _written.Add(name);
            Last = name;
            Interlocked.Increment(ref _added);
        }
        catch (InvalidDataException e) { Failed(file, e.Message); }
    }

    private void Failed(string file, string why) { _failed++; _problem ??= $"{Path.GetFileName(file)}: {why}"; }
}

/// <summary>What the names of samples say.</summary>
public static partial class SampleName
{
    /// <summary>A name that is safe as a file name everywhere.</summary>
    public static string Clean(string name)
    {
        var s = new string([.. name.Select(c => char.IsLetterOrDigit(c) || " -_#+&(),'".Contains(c) ? c : ' ')]);
        s = Spaces().Replace(s, " ").Trim();
        if (s.Length > 60) s = s[..60].Trim();
        return s.Length == 0 ? "Sound" : Reserved().IsMatch(s) ? s + "_" : s;
    }

    [GeneratedRegex(" {2,}")] private static partial Regex Spaces();
    [GeneratedRegex("^(con|prn|aux|nul|com[0-9]|lpt[0-9])$", RegexOptions.IgnoreCase)] private static partial Regex Reserved();
    [GeneratedRegex("(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])|(?<=[A-Za-z])(?=[0-9])|(?<=[0-9])(?=[A-Za-z])|[^A-Za-z0-9]+")] private static partial Regex Words();

    /// <summary>Other percussion, which goes to the sampler's rows.</summary>
    public const int Percussion = Groove.DrumCount;

    // The first that fits counts, so the more particular come first. Short codes only count as whole words.
    private static readonly (int Drum, string[] Parts, string[] Codes)[] Kinds =
    [
        (Groove.Pedal, ["pedalhat", "hatpedal", "foothat", "hatfoot", "footclose", "hihatpedal", "pedalhihat", "hihatfoot"], ["pedal", "foot", "phh", "hhp"]),
        (Groove.OpenHat, ["openhat", "openhi", "hatopen", "openhh", "hihatopen", "hhopen", "openedhat", "hatsopen"], ["oh", "ohh", "hho", "ophat", "ohat"]),
        (Groove.Hat, ["closedhat", "closehat", "hihat", "hat"], ["ch", "chh", "chat", "hh", "hhc", "hats"]),
        (Groove.Kick, ["kick", "bassdrum", "bassdrm"], ["bd", "kik", "kck", "kd"]),
        (Groove.Rim, ["rimshot", "sidestick", "crossstick", "rim"], ["rs", "stick"]),
        (Groove.Snare, ["snare", "snr"], ["sd", "sn"]),
        (Groove.Clap, ["clap", "snap"], ["cp", "clp", "hc"]),
        (Groove.LowTom, ["lowtom", "tomlow", "lotom", "tomlo", "floortom", "tomfloor"], ["lt", "ft"]),
        (Groove.HighTom, ["hightom", "tomhigh", "hitom", "tomhi", "racktom", "tomrack"], ["ht"]),
        (Groove.Tom, ["tom"], ["mt", "tm"]),
        (Groove.Ride, ["ride"], ["rd", "rc"]),
        (Groove.Crash, ["crash", "splash", "china", "cymbal"], ["cr", "cc", "cy", "cym"]),
        (Groove.Bell, ["cowbell", "bell", "agogo", "triangle"], ["cb", "cow"]),
        (Percussion, ["shaker", "tamb", "conga", "bongo", "clave", "maraca", "guiro", "cabasa", "timbale", "woodblock", "perc"], ["ma", "cl"]),
    ];

    /// <summary>The drum row a name is about, <see cref="Percussion"/>, or -1. Loops aren't single drums.</summary>
    public static int DrumOf(string name)
    {
        var words = Words().Split(name[(name.LastIndexOf('/') + 1)..]).Where(w => w.Length > 0).Select(w => w.ToLowerInvariant()).ToArray();
        string all = string.Concat(words);
        if (all.Contains("loop") || all.Contains("bpm")) return -1;
        foreach (var (drum, parts, codes) in Kinds)
            if (words.Any(codes.Contains) || parts.Any(p => p.Length > 4 ? all.Contains(p) : words.Any(w => w == p || w == p + "s" || (p.Length == 4 && w.Contains(p))))) return drum;
        return -1;
    }

    /// <summary>The name without its pack.</summary>
    public static string Short(string name) => name[(name.LastIndexOf('/') + 1)..];
    public static string PackOf(string name) => name.LastIndexOf('/') is > 0 and var i ? name[..i] : "";
}

/// <summary>A drum kit of the user's own: samples and built-in drums, with how each is set.</summary>
public sealed record UserKit(string Name, Dictionary<string, float> Values, Dictionary<string, string> Sounds)
{
    private static IEnumerable<ParamId> Controls(int row) => row < Groove.DrumCount
        ? [ParamId.DrumLevel1 + row, ParamId.DrumTune1 + row, ParamId.DrumDecay1 + row, ParamId.DrumSound1 + row]
        : [ParamId.SampleLevel1 + row - Groove.DrumCount, ParamId.SampleTune1 + row - Groove.DrumCount, ParamId.SampleDecay1 + row - Groove.DrumCount];

    public static UserKit From(Patch p, string name)
    {
        var rows = Enumerable.Range(0, Groove.RowCount).Where(r => r < Groove.DrumCount || p.SoundOf(r) is not null).ToArray();
        return new(name, rows.SelectMany(Controls).ToDictionary(id => id.ToString(), id => p[id]),
            rows.Where(r => p.SoundOf(r) is not null).ToDictionary(r => Groove.DrumNames[r], r => p.SoundOf(r)!));
    }

    /// <summary>Puts the kit into a sound. The sampler's rows only change where the kit has something for them.</summary>
    public void PutInto(Patch p)
    {
        foreach (var (key, value) in Values)
            if (Enum.TryParse<ParamId>(key, out var id) && Enumerable.Range(0, Groove.RowCount).Any(r => Controls(r).Contains(id))) p[id] = value;
        for (int r = 0; r < Groove.RowCount; r++)
        {
            string? sound = Sounds.GetValueOrDefault(Groove.DrumNames[r]);
            if (r < Groove.DrumCount || sound is not null) p.PutSound(r, sound);
        }
    }

    public bool Matches(Patch p) => Enumerable.Range(0, Groove.RowCount).All(r => p.SoundOf(r) == Sounds.GetValueOrDefault(Groove.DrumNames[r]) || (r >= Groove.DrumCount && !Sounds.ContainsKey(Groove.DrumNames[r])))
        && Values.All(v => !Enum.TryParse<ParamId>(v.Key, out var id) || MathF.Abs(p[id] - v.Value) < 1e-4f);
}
