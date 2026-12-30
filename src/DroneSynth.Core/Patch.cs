using System.Text.Json;

namespace DroneSynth.Core;

/// <summary>The panel's jacks. Names are used in preset files.</summary>
public enum Jack
{
    LfoRateIn, LfoResetIn, Wave1Out, Wave2Out,
    Pitch1In, Pwm1In, Cutoff1In, Drone1Out,
    Pitch2In, Pwm2In, Cutoff2In, Drone2Out,
    AuxIn, MainOut, PhonesOut,
    RandomOut, DriftOut, // software extras
    ClockOut, KickOut, BassOut, // from the groove section
}

/// <summary>A patch cable. Level is the built-in attenuverter, -1..+1.</summary>
public sealed record Cable(Jack From, Jack To, float Level = 1f);

public static class Jacks
{
    public static readonly int Count = Enum.GetValues<Jack>().Length;
    public static bool IsOutput(Jack j) => j is Jack.Wave1Out or Jack.Wave2Out or Jack.Drone1Out
        or Jack.Drone2Out or Jack.MainOut or Jack.PhonesOut
        or Jack.RandomOut or Jack.DriftOut or Jack.ClockOut or Jack.KickOut or Jack.BassOut;
}

/// <summary>A complete sound: every control, the patch cables, the groove's patterns and the mixer's groups.</summary>
public sealed class Patch
{
    public string Name { get; set; } = "INIT";
    public float[] Values { get; private set; } = Params.Defaults();
    public List<Cable> Cables { get; private set; } = [];
    public Groove Groove { get; private set; } = new();
    /// <summary>Names of the sampler's sounds, kept as files in the samples folder. Null = empty slot.</summary>
    public string?[] Samples { get; private set; } = new string?[Groove.SampleCount];
    /// <summary>Samples that drums, synth lines and drones play in place of their own sound, counted like the mixer's tracks. The sampler's rows are in <see cref="Samples"/>.</summary>
    private string?[] _sounds = new string?[Mix.Tracks];
    /// <summary>The sample an instrument plays, or null for its own sound.</summary>
    public string? SoundOf(int track) => IsSlot(track) ? Samples[track - Groove.DrumCount] : _sounds[track];
    public void PutSound(int track, string? sample) { if (IsSlot(track)) Samples[track - Groove.DrumCount] = sample; else _sounds[track] = sample; }
    private static bool IsSlot(int track) => track is >= Groove.DrumCount and < Groove.RowCount;

    public float this[ParamId id]
    {
        get => Values[(int)id];
        set => Values[(int)id] = Params.Get(id).Clamp(value);
    }

    /// <summary>What the mixer's groups are called.</summary>
    public string[] GroupNames { get; private set; } = [.. Mix.GroupNames];

    /// <summary>The user's drawn waves; null where nothing is drawn. A drawing is replaced, never changed.</summary>
    public float[]?[] Waves { get; private set; } = new float[]?[Core.Waves.Mine];

    /// <summary>One steady tone from drone I and nothing else: no movement, effects, cables, notes or second drone.</summary>
    /// <param name="wave">One of <see cref="Core.Waves.Names"/>.</param>
    public static Patch Blank(int wave)
    {
        var p = new Patch { Name = "BLANK SLATE" };
        const int second = ParamId.XWave2 - ParamId.XWave1;
        for (int d = 0; d < 2; d++)
        {
            void Set(ParamId id, float v) => p[id + d * second] = v;
            Set(ParamId.Pitch1, Params.ExpInverse(220f, Params.PitchMin, Params.PitchMax)); // high enough for a phone's speaker
            Set(ParamId.OscMix1, 0);
            Set(ParamId.OscDepth1, 0.5f);
            Set(ParamId.CutDepth1, 0.5f);
            Set(ParamId.Cutoff1, 1);
            Set(ParamId.Reso1, 0);
            Set(ParamId.Volume1, d == 0 ? 0.6f : 0);
            p[ParamId.DroneOn1 + d] = 0;
            p[ParamId.WaveShape1 + d] = wave;
        }
        foreach (var id in new[] { ParamId.DelayMix, ParamId.ReverbMix, ParamId.Evolve, ParamId.Analog, ParamId.Pump, ParamId.Play, ParamId.SeqOn }) p[id] = 0;
        return p;
    }

    public Patch Clone() => new() { Waves = [.. Waves], Name = Name, Values = (float[])Values.Clone(), Cables = [.. Cables], Groove = Groove.Clone(), Samples = (string?[])Samples.Clone(), _sounds = [.. _sounds], GroupNames = [.. GroupNames] };

    /// <summary>
    /// Connects two jacks in either order. An output can feed several inputs; an input takes one cable,
    /// so a new one replaces the old. Returns false for output-output or input-input.
    /// </summary>
    public bool Connect(Jack a, Jack b, float level = 1f)
    {
        if (Jacks.IsOutput(a) == Jacks.IsOutput(b)) return false;
        var (from, to) = Jacks.IsOutput(a) ? (a, b) : (b, a);
        Cables.RemoveAll(c => c.To == to);
        Cables.Add(new Cable(from, to, Math.Clamp(level, -1f, 1f)));
        return true;
    }

    /// <summary>Unplugs an input's cable, or every cable on an output.</summary>
    public bool Disconnect(Jack j) => Cables.RemoveAll(c => c.From == j || c.To == j) > 0;

    private sealed record Dto(string? Name, Dictionary<string, float>? Values, List<CableDto>? Cables, List<PatternDto>? Patterns, string? Song, List<string?>? Samples, List<string?>? Groups, Dictionary<string, string>? Meters = null, List<string?>? Waves = null, Dictionary<string, string?>? Sounds = null);
    private sealed record PatternDto(Dictionary<string, string>? Drums, Dictionary<string, string>? Lines, int Bars = 1);
    private sealed record CableDto(string? From, string? To, float Level);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(new Dto(Name,
        Params.All.ToDictionary(p => p.Id.ToString(), p => Values[(int)p.Id]),
        Cables.Select(c => new CableDto(c.From.ToString(), c.To.ToString(), c.Level)).ToList(),
        Enumerable.Range(0, Groove.PatternCount).Select(i => new PatternDto(
            Groove.DrumNames.Select((n, d) => (n, d)).ToDictionary(x => x.n, x => Groove[i].DrumText(x.d)),
            Groove.LineNames.Select((n, l) => (n, l)).ToDictionary(x => x.n, x => Groove[i].LineText(x.l)), Groove[i].Bars)).ToList(),
        Groove.SongText, [.. Samples], [.. GroupNames],
        Enumerable.Range(0, Groove.TrackCount).Where(t => Groove.MeterOf(t) > 0).ToDictionary(TrackName, t => Meter.Every[Groove.MeterOf(t)].Name),
        [.. Waves.Select(w => w is null ? null : Core.Waves.ToText(w))],
        Enumerable.Range(0, Mix.Tracks).Where(t => _sounds[t] is not null).ToDictionary(Mix.TrackName, t => _sounds[t])), Json);
    private static string TrackName(int track) => track < Groove.RowCount ? Groove.DrumNames[track] : Groove.LineNames[track - Groove.RowCount];

    /// <summary>Reads a preset. Unknown or missing entries fall back to defaults so old files keep loading.</summary>
    public static Patch FromJson(string text)
    {
        var dto = JsonSerializer.Deserialize<Dto>(text) ?? throw new JsonException("Empty preset");
        var p = new Patch { Name = dto.Name ?? "UNTITLED" };
        foreach (var (key, value) in dto.Values ?? [])
            if (Enum.TryParse<ParamId>(key, out var id) && Enum.IsDefined(id)) p[id] = value;
        foreach (var c in dto.Cables ?? [])
            if (Enum.TryParse<Jack>(c.From, out var f) && Enum.TryParse<Jack>(c.To, out var t)
                && Enum.IsDefined(f) && Enum.IsDefined(t) && float.IsFinite(c.Level))
                p.Connect(f, t, c.Level);
        p.Groove.SongText = dto.Song ?? "";
        for (int i = 0; i < Math.Min(Groove.SampleCount, dto.Samples?.Count ?? 0); i++) p.Samples[i] = dto.Samples![i];
        for (int t = 0; t < Mix.Tracks && dto.Sounds is not null; t++) if (!IsSlot(t)) p._sounds[t] = dto.Sounds.GetValueOrDefault(Mix.TrackName(t));
        for (int i = 0; i < Math.Min(Mix.Groups, dto.Groups?.Count ?? 0); i++) p.GroupNames[i] = Mix.CleanName(dto.Groups![i]) ?? Mix.GroupNames[i];
        for (int i = 0; i < Math.Min(Core.Waves.Mine, dto.Waves?.Count ?? 0); i++) p.Waves[i] = Core.Waves.FromText(dto.Waves![i]);
        for (int t = 0; t < Groove.TrackCount && dto.Meters is not null; t++) // before the patterns, whose lengths follow from it
            if (dto.Meters.TryGetValue(TrackName(t), out string? meter) && Meter.Find(meter ?? "") is > 0 and var m) p.Groove.SetMeter(t, m, false);
        for (int i = 0; i < Math.Min(Groove.PatternCount, dto.Patterns?.Count ?? 0); i++)
        {
            p.Groove[i].SetBars(dto.Patterns![i]?.Bars ?? 1);
            foreach (var (name, steps) in dto.Patterns[i]?.Drums ?? [])
                if (Array.IndexOf(Groove.DrumNames, name) is >= 0 and var d) p.Groove[i].Drum(d, steps ?? "");
            foreach (var (name, steps) in dto.Patterns[i]?.Lines ?? [])
                if (Array.IndexOf(Groove.LineNames, name) is >= 0 and var l) p.Groove[i].Line(l, steps ?? "");
        }
        return p;
    }
}
