namespace DroneSynth.Core;

/// <summary>
/// What endless music goes by: a mood, a genre or both. Scales are used when no key is chosen. Progressions are the chords as steps of the scale,
/// for scales of seven notes. Contour is where melodies head: +1 up, -1 down. Strum, Pulse and Beat are written in sixteenths;
/// without them chords and bass are held and drums fall where they like.
/// </summary>
public sealed record Style(string Name, string About, int[] Scales, int[][] Progressions, int Bpm, float Pace, float Notes, int Drums)
{
    internal int Contour { get; init; }
    internal int[] Phrases { get; init; } = [20, 24, 28, 32, 40, 48]; // rarely the length of a bar, so they meet the chords somewhere new each time
    internal int[] Strong { get; init; } = [0, 2, 4, 7];
    internal int[] Between { get; init; } = [1, 3, 5, 6];
    internal int[] Lengths { get; init; } = [8, 12, 16, 24, 32];
    internal int Higher { get; init; } // semitones the melody and chords are moved by
    internal int[] Strum { get; init; } = [];
    internal int[] Pulse { get; init; } = [];
    internal (int Row, string Steps)[] Beat { get; init; } = [];
    internal float Attack { get; init; } = 0.7f;
    internal float Decay { get; init; } = 0.85f;
    internal float Drones { get; init; } = 1f;
    internal string[] Bass { get; init; } = ["Sub bass", "Rubber", "Reese growl", "Hollow choir", "Soft pad"];
    internal string[] Lead { get; init; } = ["Bell", "Glass", "Whistle", "Pluck", "Electric piano", "Square lead", "Strings"];
    internal string[] Chords { get; init; } = ["Soft pad", "Strings", "Hollow choir", "Organ", "Electric piano", "Brass"];
    internal string[] Kits { get; init; } = ["Cavern", "Minimal", "808", "Lo-fi", "Acoustic", "Classic"];

    // Mostly for genres
    public bool World { get; init; } // listed under "around the world"
    internal int Steps { get; init; } = Groove.Steps; // in a bar
    internal int Beats { get; init; } = 4; // steps from one strong beat to the next
    internal float Swing { get; init; } = -1f; // below zero: as the user has it
    internal int[]? Voicing { get; init; } // the chord as steps above its root; empty for a line of single notes instead of chords
    internal int[] Walk { get; init; } = []; // where each note of Pulse goes, in steps above the chord
    internal bool HeldBass { get; init; } = true; // long bass notes when there is no Pulse
    internal int Grid { get; init; } = 2; // sixteenths between places a melody note may start
    internal float Fill { get; init; } = -1f; // how likely one is; below zero: sparse
    internal bool Run { get; init; } // melodies move by step, like a tune, rather than picking notes of the chord
    internal float Slides { get; init; }
    internal int LeadHigher { get; init; }
    internal float Wet { get; init; } = 1f; // echo and reverb
    internal bool Fills { get; init; } // toms at the end of every eighth bar
    internal int CrashEvery { get; init; } = 1; // bars from one crash to the next
    internal int[] Core { get; init; } = []; // instruments that never rest
    internal int[] Extra { get; init; } = [Groove.Rim, Groove.Bell, Groove.Ride, Groove.HighTom]; // drums that may join the beat
    /// <summary>The sections a piece goes through, over and over. A genre always has some; ambient has none.</summary>
    internal Section[] Form { get; init; } = [];
    internal int Rounds { get; init; } // times through the form before a whole new tune; 0: a part at a time changes
    internal string Repeats { get; init; } = "abac"; // which bars of every four are alike; the last differs from one four to the next
    internal int ChordEvery { get; init; } // bars to a chord when the genre fixes that; 0: as the pace is
    internal bool FlatSeven { get; init; } // the chord below home stands in for the fifth in scales with a low seventh
    internal bool Cadence { get; init; } // tunes ask halfway and come home at the end
    internal Walking Walking { get; init; }
    internal int Ahead { get; init; } = 99; // the sixteenth from which bass and chords already play the next bar's chord
    internal bool Blue { get; init; } // bends thirds and fifths down, unless you chose the key
    internal bool Layered { get; init; } // everyone plays the same core melody at their own speed
    internal bool Struck => Strum.Length > 0;
    /// <summary>Whether it has any use for an instrument, in the order of <see cref="Endless.PartNames"/>.</summary>
    internal bool Uses(int part) => part switch { 0 => Pulse.Length > 0 || HeldBass, 2 => Struck || Voicing is not { Length: 0 }, > 3 => Drones > 0f, _ => true };
}

/// <summary>How a bass gets from one chord to the next.</summary>
internal enum Walking { None, Always, UpToChange }

/// <summary>
/// A part of a piece. Sections with the same tune letter share a melody and chords. Off names what is silent: b(ass), l(ead), c(hords),
/// d(rums), k(ick). Chords are one a bar; without them the genre's progressions are used.
/// </summary>
internal sealed record Section(string Name, int Bars, char Tune = 'A', string Off = "")
{
    internal int[]? Chords { get; init; }
    internal string Rest { get; init; } = "x"; // bars the melody plays in (x), leaving the others for an answer
    internal int? Centre { get; init; } // the scale step the melody stays around
    internal float Full { get; init; } = 1f; // more or fewer melody notes
    internal bool Fresh { get; init; } // made up anew each time, like a solo
    internal bool Build { get; init; } // a snare roll that gets quicker
    internal bool Falls { get; init; } // runs from high to low
    internal bool Tihai { get; init; } // ends on a figure played three times, landing on the next first beat
}

/// <summary>What a raga or maqam asks of a melody: the notes to dwell on, and those left out on the way up, as scale steps.</summary>
internal sealed record Raga(int King, int Queen, params int[] NotUp)
{
    /// <summary>By scale.</summary>
    internal static readonly Dictionary<int, Raga> Of = new()
    {
        [4] = new(3, 0, 1, 5),  // Bhimpalasi
        [10] = new(3, 0),       // Bhairavi
        [11] = new(2, 6, 4),    // Yaman
        [20] = new(5, 1),       // Bhairav
        [26] = new(5, 2, 4),    // Todi
        [27] = new(2, 6),       // Purvi
        [29] = new(2, 0),       // Malkauns
        [19] = new(3, 0), [21] = new(4, 0), [22] = new(4, 0), [23] = new(3, 0), // Hijaz, Nikriz, Rast and Bayati turn on their fourth or fifth
    };
}

/// <summary>Directions for endless music to take.</summary>
public static class Mood
{
    /// <summary>Settings keep a mood's position in this list, so only ever add to the end.</summary>
    public static readonly Style[] All =
    [
        new("Any", "Goes wherever it likes", [2, 3, 4, 5, 6, 11, 12, 30, 32, 33, 35, 36], [], 90, 0.35f, 0.3f, 1),
        new("Happy", "Warm and sunny, with a gentle bounce", [2, 2, 12], [[0, 4, 5, 3], [0, 3, 0, 4], [0, 5, 3, 4]], 108, 0.55f, 0.5f, 1)
        {
            Phrases = [16, 32], Strong = [0, 2, 4, 7, 9], Between = [1, 3, 5, 6, 8], Lengths = [4, 6, 8, 12], Higher = 3, Strum = [0, 6, 8, 14], Pulse = [0, 6, 8],
            Beat = [(Groove.Kick, "x.......x......."), (Groove.Clap, "....x.......x..."), (Groove.Hat, "x.x.x.x.x.x.x.xo")], Attack = 0.2f, Decay = 0.6f, Drones = 0.35f,
            Bass = ["Rubber", "Picked", "Sub bass"], Lead = ["Bell", "Glass", "Pluck", "Electric piano", "Whistle"], Chords = ["Electric piano", "Organ", "Soft pad"], Kits = ["Acoustic", "Classic", "Minimal"],
        },
        new("Sad", "Slow, sinking lines in a minor key", [3, 8], [[0, 5, 3, 4], [0, 3, 5, 4], [0, 4, 5, 3]], 62, 0.3f, 0.2f, 0)
        {
            Contour = -1, Phrases = [32, 48], Strong = [0, 2, 4, 5], Between = [1, 3, 6], Lengths = [16, 24, 32, 48], Attack = 0.75f, Decay = 0.95f, Drones = 0.7f,
            Bass = ["Sub bass", "Soft pad", "Hollow choir"], Lead = ["Strings", "Electric piano", "Whistle"], Chords = ["Strings", "Soft pad", "Hollow choir"], Kits = ["Cavern", "Lo-fi"],
        },
        new("Upbeat", "Quick, with a steady dance beat", [2, 12, 4], [[0, 3, 4, 3], [0, 5, 3, 4], [0, 4, 3, 4]], 124, 0.55f, 0.65f, 2)
        {
            Phrases = [16, 16, 32], Lengths = [3, 4, 6, 8], Higher = 2, Strum = [2, 6, 10, 14], Pulse = [0, 2, 4, 6, 8, 10, 12, 14],
            Beat = [(Groove.Kick, "x...x...x...x..."), (Groove.Clap, "....x.......x..."), (Groove.Hat, "x.xox.x.x.xox.x."), (Groove.OpenHat, "..x...x...x...x.")], Attack = 0.02f, Decay = 0.4f, Drones = 0.2f,
            Bass = ["Rubber", "Acid", "Picked"], Lead = ["Pluck", "Square lead", "Saw lead", "Bell"], Chords = ["Stab", "Electric piano", "Organ"], Kits = ["909", "808", "Classic"],
        },
        new("Triumphant", "Rising fanfares over a march", [2, 12], [[0, 3, 4, 0], [5, 3, 0, 4], [0, 4, 3, 4]], 100, 0.45f, 0.4f, 2)
        {
            Contour = 1, Phrases = [16, 32], Strong = [0, 2, 4, 7, 9], Between = [4, 7], Lengths = [8, 12, 16, 24], Higher = 2, Strum = [0, 8, 14], Pulse = [0, 4, 8, 12],
            Beat = [(Groove.Kick, "x.....x.x......."), (Groove.Snare, "....x..o....x.xx"), (Groove.LowTom, "x.......x.x....."), (Groove.Crash, "x...............")], Attack = 0.3f, Decay = 0.8f, Drones = 0.6f,
            Bass = ["Reese growl", "Sub bass", "Brass"], Lead = ["Brass", "Saw lead", "Strings"], Chords = ["Brass", "Strings", "Organ"], Kits = ["Acoustic", "Cavern", "909"],
        },
        new("Melancholy", "Wistful and listless, never quite settling", [4, 3], [[0, 3, 0, 6], [5, 6, 0, 0], [0, 2, 3, 6]], 72, 0.25f, 0.25f, 1)
        {
            Contour = -1, Phrases = [28, 40, 48], Strong = [0, 2, 6, 8], Between = [1, 4, 5], Lengths = [12, 16, 24, 32], Attack = 0.6f, Decay = 0.9f, Drones = 0.7f,
            Beat = [(Groove.Rim, "....o.......x..."), (Groove.Hat, "x...o...x...o..."), (Groove.Kick, "x.........o.....")],
            Bass = ["Soft pad", "Sub bass"], Lead = ["Electric piano", "Glass", "Whistle"], Chords = ["Electric piano", "Soft pad", "Hollow choir"], Kits = ["Lo-fi", "Minimal"],
        },
        new("Focused", "Steady and even, nothing to distract you", [6, 4, 5], [[0, 0, 3, 0], [0, 0, 3, 4]], 96, 0.15f, 0.35f, 1)
        {
            Phrases = [16], Strong = [0, 4], Between = [2, 4, 7], Lengths = [4, 6, 8], Pulse = [0, 8], Beat = [(Groove.Kick, "x.......x......."), (Groove.Hat, "..x...x...x...x."), (Groove.Rim, "......o.......o.")],
            Drones = 0.8f, Bass = ["Sub bass", "Rubber"], Lead = ["Pluck", "Glass", "Electric piano"], Chords = ["Soft pad", "Hollow choir"], Kits = ["Minimal", "808"],
        },
        new("Calm", "Slow and open, for resting", [5, 2, 11], [[0, 3, 0, 3], [0, 4, 3, 0]], 60, 0.2f, 0.12f, 0)
        {
            Strong = [0, 2, 4], Between = [1, 4], Lengths = [16, 24, 32, 48], Attack = 0.8f, Decay = 0.95f,
            Bass = ["Sub bass", "Soft pad"], Lead = ["Bell", "Glass", "Whistle"], Chords = ["Soft pad", "Hollow choir", "Strings"], Kits = ["Cavern", "Minimal"],
        },
        new("Dreamy", "Floating, bright and far away", [11, 36, 30], [[0, 1, 0, 1], [0, 1, 4, 0], [0, 6, 1, 0]], 78, 0.35f, 0.35f, 1)
        {
            Strong = [0, 4, 6, 8], Between = [1, 3, 5, 9], Lengths = [8, 16, 24, 32], Higher = 5, Attack = 0.75f, Decay = 0.95f, Drones = 0.7f,
            Bass = ["Soft pad", "Hollow choir"], Lead = ["Glass", "Bell", "Whistle"], Chords = ["Hollow choir", "Soft pad", "Strings"], Kits = ["Cavern", "Minimal"],
        },
        new("Mysterious", "Dark corners and unexpected turns", [10, 33, 8, 26], [[0, 1, 0, 6], [0, 1, 3, 1], [0, 5, 1, 0]], 74, 0.35f, 0.25f, 1)
        {
            Strong = [0, 1, 4, 5], Between = [1, 3, 6], Lengths = [8, 16, 32], Higher = -4,
            Bass = ["Reese growl", "Sub bass", "Hollow choir"], Lead = ["Whistle", "Strings", "Glass", "Bell"], Chords = ["Hollow choir", "Strings"], Kits = ["Cavern", "Industrial", "Lo-fi"],
        },
        new("Romantic", "Warm, close and a little breathless", [2, 8, 11], [[0, 5, 3, 4], [0, 2, 3, 4], [3, 4, 2, 5]], 76, 0.35f, 0.35f, 0)
        {
            Strong = [0, 2, 4, 6, 9], Between = [1, 3, 5, 7], Lengths = [8, 12, 16, 24], Strum = [0, 8], Attack = 0.3f, Decay = 0.9f, Drones = 0.4f, Slides = 0.15f,
            Bass = ["Upright bass", "Soft pad"], Lead = ["Strings", "Fiddle", "Flute", "Electric piano"], Chords = ["Electric piano", "Strings"], Kits = ["Minimal", "Acoustic"],
        },
        new("Hopeful", "Starting low and looking up", [2, 11, 12], [[5, 3, 0, 4], [3, 4, 5, 0], [0, 4, 3, 4]], 92, 0.4f, 0.4f, 1)
        {
            Contour = 1, Phrases = [16, 32], Lengths = [6, 8, 12, 16], Higher = 2, Strum = [0, 6, 12], Pulse = [0, 8], Attack = 0.25f, Decay = 0.8f, Drones = 0.5f,
            Beat = [(Groove.Kick, "x.......x......."), (Groove.Hat, "..x...x...x...x."), (Groove.Rim, "............x...")],
            Bass = ["Soft pad", "Rubber"], Lead = ["Electric piano", "Bell", "Strings"], Chords = ["Electric piano", "Strings", "Soft pad"], Kits = ["Minimal", "Acoustic"],
        },
        new("Playful", "Skipping about and changing its mind", [5, 2, 12], [[0, 4, 0, 3], [0, 1, 4, 0], [0, 3, 1, 4]], 116, 0.7f, 0.55f, 1)
        {
            Phrases = [12, 16, 20], Strong = [0, 2, 4, 7], Between = [1, 5, 8, 9], Lengths = [2, 3, 4, 6], Higher = 7, Strum = [3, 6, 11, 14], Pulse = [0, 5, 8, 13], Attack = 0.02f, Decay = 0.3f, Drones = 0.2f,
            Beat = [(Groove.Kick, "x....x..x......."), (Groove.Rim, "...x..x....x..x."), (Groove.Bell, "......o.......o."), (Groove.Hat, "x.x.x.x.x.x.x.x.")],
            Bass = ["Upright bass", "Rubber"], Lead = ["Pluck", "Metal bars", "Whistle", "Flute"], Chords = ["Pluck", "Clean guitar", "Electric piano"], Kits = ["Minimal", "Acoustic", "Classic"],
        },
        new("Angry", "Loud, low and clenched", [10, 13, 8], [[0, 1, 0, 1], [0, 0, 5, 1], [0, 1, 6, 5]], 136, 0.6f, 0.55f, 2)
        {
            Phrases = [16, 16, 12], Strong = [0, 0, 4], Between = [1, 2, 6], Lengths = [2, 4, 6], Higher = -5, Strum = [0, 3, 6, 8, 11, 14], Pulse = [0, 2, 3, 6, 8, 10, 11, 14], Attack = 0.01f, Decay = 0.3f, Drones = 0.8f,
            Beat = [(Groove.Kick, "x..x..x.x..x..x."), (Groove.Snare, "....x.......x..x"), (Groove.OpenHat, "x...x...x...x...")],
            Bass = ["Distorted bass", "Reese growl"], Lead = ["Fuzz guitar", "Hoover", "Saw lead"], Chords = ["Fuzz guitar", "Stab"], Kits = ["Industrial", "Acoustic"],
        },
        new("Tense", "Something is about to happen", [10, 16, 13, 26], [[0, 1, 0, 1], [0, 0, 1, 0]], 104, 0.3f, 0.3f, 1)
        {
            Phrases = [12, 20, 28], Strong = [0, 1, 4], Between = [1, 3, 5], Lengths = [3, 4, 16], Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Attack = 0.6f, Decay = 0.9f, Drones = 1f,
            Beat = [(Groove.Kick, "x..x............"), (Groove.Hat, "x.x.x.x.x.x.x.x."), (Groove.LowTom, "..............o.")],
            Bass = ["Sub bass", "Strings"], Lead = ["Strings", "Glass", "Metal bars"], Chords = ["Strings", "Hollow choir"], Kits = ["Cavern", "Industrial", "Minimal"],
        },
        new("Epic", "Huge drums and a wide horizon", [3, 4, 8], [[0, 5, 2, 6], [0, 3, 5, 6], [5, 6, 0, 0]], 88, 0.45f, 0.4f, 2)
        {
            Contour = 1, Phrases = [32, 64], Lengths = [8, 16, 24, 32], Strum = [0, 6, 12], Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Attack = 0.25f, Decay = 0.9f,
            Beat = [(Groove.Kick, "x.....x.x......."), (Groove.LowTom, "x..x..x.x..x..x."), (Groove.Tom, "....x.......x.xx"), (Groove.Crash, "x...............")], CrashEvery = 4,
            Bass = ["Reese growl", "Strings"], Lead = ["Brass", "Strings", "Hollow choir"], Chords = ["Brass", "Strings", "Hollow choir"], Kits = ["Cavern", "Acoustic"],
        },
        new("Nostalgic", "An old tape found in a drawer", [2, 12, 4], [[0, 2, 3, 0], [0, 5, 3, 0], [3, 0, 1, 0]], 80, 0.3f, 0.35f, 1)
        {
            Phrases = [16, 32], Strong = [0, 2, 4, 6], Between = [1, 5, 7], Lengths = [6, 8, 12, 16], Strum = [0, 10], Pulse = [0, 10], Attack = 0.1f, Decay = 0.8f, Drones = 0.5f, Swing = 0.3f,
            Beat = [(Groove.Kick, "x.........x....."), (Groove.Rim, "....x.......x..."), (Groove.Hat, "x.x.x.x.x.x.x.x.")],
            Bass = ["Upright bass", "Sub bass"], Lead = ["Bell", "Electric piano", "Whistle"], Chords = ["Electric piano", "Organ"], Kits = ["Lo-fi"],
        },
        new("Lonely", "One voice in a very large room", [3, 6, 4], [[0, 0, 5, 5], [0, 3, 0, 4]], 58, 0.15f, 0.15f, 0)
        {
            Contour = -1, Phrases = [48, 40], Strong = [0, 2, 4], Between = [3, 6], Lengths = [16, 24, 48], Attack = 0.9f, Decay = 0.95f, Drones = 0.9f, Wet = 1.3f,
            Bass = ["Sub bass"], Lead = ["Whistle", "Reed", "Flute"], Chords = ["Hollow choir", "Soft pad"], Kits = ["Cavern"],
        },
        new("Hypnotic", "Round and round until you forget the time", [6, 10, 4], [[0]], 112, 0.1f, 0.5f, 2)
        {
            Phrases = [12, 16, 20], Strong = [0, 4, 7], Between = [2, 3, 6], Lengths = [3, 4], Pulse = [0, 3, 6, 10, 12], Attack = 0.6f, Decay = 0.9f, Drones = 1f,
            Beat = [(Groove.Kick, "x...x...x...x..."), (Groove.Hat, "..x...x...x...x."), (Groove.Rim, "x..x..x..x..x..x")],
            Bass = ["Rubber", "Sub bass"], Lead = ["Pluck", "Metal bars", "Acid"], Chords = ["Soft pad", "Hollow choir"], Kits = ["Minimal", "909", "808"],
        },
        new("Sleepy", "Slower and softer than anything else here", [5, 2], [[0, 3], [0]], 50, 0.05f, 0.05f, 0)
        {
            Contour = -1, Phrases = [48], Strong = [0, 2, 4], Between = [1], Lengths = [24, 32, 48], Higher = -3, Attack = 1f, Decay = 1f, Drones = 0.8f, Wet = 1.2f,
            Bass = ["Sub bass", "Soft pad"], Lead = ["Glass", "Bell"], Chords = ["Soft pad", "Hollow choir"], Kits = ["Minimal"],
        },
    ];
}
