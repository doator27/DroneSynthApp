namespace DroneSynth.Core;

/// <summary>A starting sound for one instrument: the controls it sets, leaving everything else alone.</summary>
public sealed record Tone(string Name, string Note, (ParamId Id, float Value)[] Values)
{
    /// <summary>True when the sound is set exactly like this.</summary>
    public bool Matches(Patch p) => Values.All(v => MathF.Abs(p[v.Id] - v.Value) < 1e-4f);
}

/// <summary>Sounds to choose from: whole drum kits, single drums, synth lines and drones.</summary>
public static class Tones
{
    // Kit, then tune and decay for each drum in row order.
    private static readonly (string Name, string Note, int Kit, float[] Tune, float[] Decay)[] KitTable =
    [
        ("Classic", "The app's own drums", 0, [.4f, .4f, .4f, .4f, .4f, .4f, .4f, .4f, .4f, .4f, .4f, .4f, .4f], [.45f, .45f, .4f, .35f, .45f, .4f, .4f, .4f, .45f, .38f, .5f, .5f, .4f]),
        ("808", "Long boom, soft snare", 1, [.3f, .45f, .4f, .5f, .5f, .35f, .5f, .5f, .3f, .4f, .45f, .5f, .5f], [.85f, .4f, .5f, .25f, .5f, .6f, .35f, .45f, .65f, .55f, .5f, .4f, .3f]),
        ("909", "Punchy and bright", 2, [.45f, .5f, .5f, .55f, .55f, .45f, .45f, .5f, .45f, .45f, .55f, .55f, .55f], [.4f, .45f, .4f, .3f, .45f, .45f, .35f, .4f, .5f, .4f, .55f, .5f, .35f]),
        ("Acoustic", "Dry, like a real kit", 3, [.5f, .35f, .35f, .35f, .3f, .4f, .3f, .3f, .4f, .4f, .3f, .4f, .35f], [.3f, .4f, .3f, .3f, .4f, .45f, .3f, .4f, .5f, .4f, .65f, .65f, .3f]),
        ("Lo-fi", "Dusty old sampler", 4, [.35f, .3f, .35f, .3f, .25f, .35f, .3f, .3f, .35f, .35f, .25f, .3f, .3f], [.45f, .35f, .35f, .25f, .3f, .4f, .35f, .35f, .45f, .35f, .35f, .4f, .3f]),
        ("Industrial", "Metal and overload", 5, [.35f, .25f, .25f, .2f, .2f, .3f, .2f, .15f, .3f, .3f, .15f, .15f, .2f], [.55f, .55f, .55f, .4f, .55f, .55f, .5f, .6f, .6f, .5f, .7f, .6f, .45f]),
        ("Minimal", "Tiny clicks", 1, [.55f, .7f, .65f, .75f, .7f, .6f, .75f, .7f, .55f, .65f, .7f, .75f, .7f], [.2f, .12f, .12f, .1f, .2f, .15f, .2f, .15f, .2f, .15f, .2f, .15f, .12f]),
        ("Cavern", "Deep, ringing on", 0, [.15f, .15f, .2f, .15f, .15f, .15f, .15f, .15f, .1f, .2f, .1f, .15f, .15f], [.9f, .8f, .85f, .7f, .85f, .9f, .8f, .9f, .95f, .9f, .9f, .9f, .8f]),
    ];

    public static readonly Tone[] Kits = [.. KitTable.Select(k => new Tone(k.Name, k.Note,
        [.. Enumerable.Range(0, Groove.DrumCount).SelectMany(d => Drum(d, k.Kit, k.Tune[d], k.Decay[d]))]))];

    private static (ParamId, float)[] Drum(int d, int kit, float tune, float decay) => [(ParamId.DrumSound1 + d, kit), (ParamId.DrumTune1 + d, tune), (ParamId.DrumDecay1 + d, decay)];

    // Extra sounds for each kind of drum: name, kit, tune, decay.
    private static readonly (string, int, float, float)[] KickExtras = [("Sub boom", 1, .15f, 1f), ("Tight punch", 2, .55f, .2f), ("Distorted", 5, .3f, .7f), ("Heartbeat", 3, .25f, .35f)],
        SnareExtras = [("Tight", 2, .65f, .2f), ("Fat", 0, .15f, .6f), ("Noise burst", 5, .5f, .8f), ("Brush", 3, .2f, .75f)],
        ClapExtras = [("Finger snap", 1, .85f, .1f), ("Hall clap", 2, .35f, .85f), ("Low slap", 4, .1f, .3f)],
        HatExtras = [("Tick", 1, .9f, .05f), ("Shaker", 3, .1f, .6f), ("Sizzle", 2, .7f, .8f), ("Crushed", 4, .6f, .4f)],
        TomExtras = [("Conga", 3, .75f, .35f), ("Synth drop", 5, .5f, .8f), ("Deep floor", 1, .1f, .9f), ("Short knock", 2, .6f, .15f)],
        RimExtras = [("Woodblock", 3, .25f, .5f), ("Clave", 1, .7f, .6f), ("Glitch", 4, .9f, .2f)],
        BellExtras = [("Cowbell", 1, .45f, .35f), ("Gong", 0, .05f, 1f), ("Anvil", 5, .6f, .7f), ("Little chime", 2, .9f, .6f)],
        CrashExtras = [("Splash", 2, .8f, .25f), ("Dark wash", 3, .1f, 1f), ("China", 5, .5f, .5f), ("Short choke", 0, .5f, .08f)],
        PedalExtras = [("Tight foot", 2, .7f, .1f), ("Loose foot", 3, .2f, .65f), ("Foot splash", 0, .5f, 1f), ("Clack", 4, .8f, .2f)],
        RideExtras = [("Ping", 1, .7f, .25f), ("Wash", 2, .3f, 1f), ("Dry stick", 3, .55f, .15f), ("Bell-like", 0, .9f, .6f)];

    /// <summary>Sounds for one drum: the one from each kit, and some of its own.</summary>
    public static Tone[] ForDrum(int d)
    {
        var extras = d switch
        {
            Groove.Kick => KickExtras, Groove.Snare => SnareExtras, Groove.Clap => ClapExtras, Groove.Hat or Groove.OpenHat => HatExtras,
            Groove.Tom or Groove.LowTom or Groove.HighTom => TomExtras, Groove.Rim => RimExtras, Groove.Bell => BellExtras, Groove.Crash => CrashExtras, Groove.Pedal => PedalExtras, _ => RideExtras,
        };
        return [.. extras.Select(e => new Tone(e.Item1, $"Made from {KitTable[e.Item2].Name}", Drum(d, e.Item2, e.Item3, e.Item4))),
            .. KitTable.Select(k => new Tone(k.Name, k.Note, Drum(d, k.Kit, k.Tune[d], k.Decay[d])))];
    }

    // Wave, cutoff in Hz, resonance, envelope, attack, decay, echo, reverb. The number says which line it suits: bass, lead or chords.
    private static readonly (string Name, int For, float[] V)[] LineTable =
    [
        ("Sub bass", 0, [.5f, 180, .1f, .1f, .05f, .6f, 0, 0]), ("Acid", 0, [1f, 260, .85f, .7f, .02f, .3f, .15f, 0]), ("Rubber", 0, [.3f, 300, .5f, .5f, .03f, .35f, 0, .05f]),
        ("Reese growl", 0, [1f, 420, .35f, .15f, .1f, .8f, 0, .15f]), ("Picked", 0, [.75f, 500, .2f, .6f, .01f, .2f, 0, .05f]),
        ("Pluck", 1, [.8f, 700, .3f, .65f, .01f, .25f, .45f, .3f]), ("Square lead", 1, [0f, 2600, .2f, .2f, .05f, .5f, .4f, .2f]), ("Bell", 1, [.5f, 6000, .1f, .3f, .01f, .75f, .5f, .5f]),
        ("Whistle", 1, [.5f, 3500, .3f, 0f, .35f, .7f, .4f, .5f]), ("Saw lead", 1, [1f, 1800, .4f, .4f, .05f, .55f, .4f, .25f]), ("Glass", 1, [.4f, 1500, .8f, .5f, .02f, .5f, .6f, .6f]),
        ("Soft pad", 2, [.7f, 700, .1f, .2f, .75f, .9f, .2f, .6f]), ("Organ", 2, [.1f, 1700, .1f, 0f, .05f, .9f, 0, .3f]), ("Strings", 2, [1f, 1300, .1f, .2f, .6f, .85f, .1f, .5f]),
        ("Stab", 2, [.95f, 600, .3f, .6f, .01f, .3f, .5f, .3f]), ("Brass", 2, [1f, 480, .2f, .5f, .3f, .65f, .1f, .3f]), ("Hollow choir", 2, [.2f, 900, .5f, .15f, .65f, .9f, .3f, .7f]),
        ("Electric piano", 2, [.45f, 1100, .15f, .45f, .01f, .65f, .15f, .3f]),
        ("Upright bass", 0, [.5f, 420, .15f, .45f, .01f, .32f, 0, .1f]), ("Distorted bass", 0, [1f, 700, .4f, .4f, .01f, .35f, 0, .05f]),
        ("Flute", 1, [.5f, 2400, .1f, .1f, .28f, .8f, .15f, .35f]), ("Fiddle", 1, [.95f, 2300, .25f, .2f, .2f, .8f, .05f, .25f]), ("Reed", 1, [.1f, 1500, .35f, .2f, .12f, .75f, .1f, .3f]),
        ("Sitar", 1, [.9f, 1400, .75f, .6f, .01f, .55f, .1f, .3f]), ("Plucked string", 1, [.75f, 1500, .2f, .6f, .01f, .35f, .1f, .25f]), ("Hoover", 1, [1f, 1500, .5f, .55f, .08f, .6f, .1f, .15f]),
        ("Metal bars", 1, [.45f, 3800, .6f, .5f, .01f, .45f, .1f, .4f]),
        ("Clean guitar", 2, [.65f, 1300, .1f, .5f, .01f, .4f, .05f, .15f]), ("Fuzz guitar", 2, [1f, 1700, .35f, .3f, .01f, .7f, 0, .15f]), ("Accordion", 2, [.15f, 2100, .1f, .05f, .1f, .85f, 0, .15f]),
    ];

    /// <summary>Sounds for a synth line, the ones that suit it first.</summary>
    public static Tone[] ForLine(int line)
    {
        ParamId P(ParamId first) => first + line * Params.LineStride;
        return [.. LineTable.OrderBy(t => t.For == line ? 0 : 1).Select(t => new Tone(t.Name, t.For switch { 0 => "Good for bass", 1 => "Good for leads", _ => "Good for chords" },
        [
            (P(ParamId.LineWave1), t.V[0]), (P(ParamId.LineCutoff1), Cut(t.V[1])), (P(ParamId.LineReso1), t.V[2]), (P(ParamId.LineEnv1), t.V[3]),
            (P(ParamId.LineAttack1), t.V[4]), (P(ParamId.LineDecay1), t.V[5]), (P(ParamId.LineEcho1), t.V[6]), (P(ParamId.LineReverb1), t.V[7]), (ParamId.WaveShape1 + Waves.FirstLine + line, 0),
        ]))];
    }

    // Wave, sub mix, sub octave, high-pass, cutoff in Hz, resonance, filter movement, movement goes to the wave (1) or pitch, its amount.
    private static readonly (string Name, string Note, float[] V)[] DroneTable =
    [
        ("Deep hum", "Mostly sub", [.6f, .7f, 1, 0, 220, .2f, .55f, 1, .5f]), ("Warm saw", "Full and round", [1f, .25f, 0, 0, 900, .2f, .6f, 1, .5f]), ("Hollow tube", "Square and woody", [0f, .1f, 0, 0, 700, .35f, .55f, 1, .6f]),
        ("Breathing", "The filter opens and closes", [.9f, .3f, 0, 0, 380, .45f, .85f, 1, .5f]), ("Shape shifter", "The wave keeps changing", [.5f, .2f, 0, 0, 1600, .2f, .5f, 1, .95f]), ("Whistling", "A singing filter", [.8f, .2f, 0, 0, 600, .92f, .7f, 1, .5f]),
        ("Thin air", "Highs only", [1f, 0f, 0, 1, 1400, .3f, .65f, 1, .6f]), ("Seasick", "The pitch sways", [.7f, .3f, 0, 0, 1000, .2f, .5f, 0, .62f]), ("Pure tone", "Almost a sine", [.5f, 0f, 0, 0, 450, .05f, .5f, 1, .5f]),
        ("Dark engine", "Low and rough", [1f, .6f, 1, 0, 300, .55f, .72f, 1, .3f]),
    ];

    /// <summary>Sounds for one drone. Pitch and volume stay.</summary>
    public static Tone[] ForDrone(int drone)
    {
        ParamId P(ParamId first) => first + drone * (ParamId.XWave2 - ParamId.XWave1);
        return [.. DroneTable.Select(t => new Tone(t.Name, t.Note,
        [
            (P(ParamId.XWave1), t.V[0]), (P(ParamId.OscMix1), t.V[1]), (P(ParamId.SubOct1), t.V[2]), (P(ParamId.Mode1), t.V[3]), (P(ParamId.Cutoff1), Cut(t.V[4])),
            (P(ParamId.Reso1), t.V[5]), (P(ParamId.CutDepth1), t.V[6]), (P(ParamId.OscDest1), t.V[7]), (P(ParamId.OscDepth1), t.V[8]), (ParamId.WaveShape1 + drone, 0),
        ]))];
    }

    private static float Cut(float hz) => Params.ExpInverse(hz, Params.CutoffMin, Params.CutoffMax);
}
