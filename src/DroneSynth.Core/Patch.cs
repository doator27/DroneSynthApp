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
}

/// <summary>A patch cable. Level is the built-in attenuverter, -1..+1.</summary>
public sealed record Cable(Jack From, Jack To, float Level = 1f);

public static class Jacks
{
    public static readonly int Count = Enum.GetValues<Jack>().Length;
    public static bool IsOutput(Jack j) => j is Jack.Wave1Out or Jack.Wave2Out or Jack.Drone1Out
        or Jack.Drone2Out or Jack.MainOut or Jack.PhonesOut
        or Jack.RandomOut or Jack.DriftOut;
}

/// <summary>A complete sound: every control plus the patch cables.</summary>
public sealed class Patch
{
    public string Name { get; set; } = "INIT";
    public float[] Values { get; private set; } = Params.Defaults();
    public List<Cable> Cables { get; private set; } = [];

    public float this[ParamId id]
    {
        get => Values[(int)id];
        set => Values[(int)id] = Params.Get(id).Clamp(value);
    }

    public Patch Clone() => new() { Name = Name, Values = (float[])Values.Clone(), Cables = [.. Cables] };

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

    private sealed record Dto(string? Name, Dictionary<string, float>? Values, List<CableDto>? Cables);
    private sealed record CableDto(string? From, string? To, float Level);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(new Dto(Name,
        Params.All.ToDictionary(p => p.Id.ToString(), p => Values[(int)p.Id]),
        Cables.Select(c => new CableDto(c.From.ToString(), c.To.ToString(), c.Level)).ToList()), Json);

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
        return p;
    }
}
