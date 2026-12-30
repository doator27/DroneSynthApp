namespace DroneSynth.Core;

/// <summary>
/// Kinds of music for endless music to play: each with its own rhythm, bass, bar length, scales and instruments. The form,
/// how tunes repeat and where they end follow what is typical of a tradition as far as three synth lines and twelve drums can.
/// </summary>
public static class Genre
{
    private const int K = Groove.Kick, S = Groove.Snare, C = Groove.Clap, H = Groove.Hat, O = Groove.OpenHat, R = Groove.Rim, B = Groove.Bell, L = Groove.LowTom, T = Groove.Tom, U = Groove.HighTom, X = Groove.Crash, D = Groove.Ride;
    private const int Bass = 0, Lead = 1, Chords = 2, Drums = 3, Drone1 = 4, Drone2 = 5;
    private static readonly int[] Triad = [0, 2, 4], Seventh = [0, 2, 4, 6], Fifth = [0, 4], None = [];

    /// <summary>What most genres share: a bass and drums that stay, short notes, no drones and a small room.</summary>
    private static readonly Style Base = new("", "", [2], [[0]], 100, 0.5f, 0.4f, 2)
    {
        Voicing = Triad, Core = [Bass, Drums], Extra = [], Drones = 0f, Wet = 0.35f, Swing = 0f, Fill = 0.35f, Lengths = [6, 8, 12], Attack = 0.02f, Decay = 0.5f, Fills = true,
    };

    /// <summary>Settings keep a genre's position in this list, so only ever add to the end.</summary>
    public static readonly Style[] All =
    [
        Mood.All[0] with { Name = "Ambient", About = "Slow and drifting, as it always was" },

        // ---- Western
        Base with
        {
            Name = "Rock", About = "Power chords and a backbeat", Scales = [3, 12, 4], Progressions = [[0, 5, 2, 6], [0, 6, 3, 0], [0, 3, 6, 3]], Bpm = 122, Voicing = Fifth,
            Strum = [0, 2, 4, 6, 8, 10, 12, 14], Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Walk = [0, 0, 0, 0, 0, 0, 0, 4], Higher = -5, LeadHigher = 3,
            Beat = [(K, "x.....x.x......."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x."), (O, "..............o.")],
            Bass = ["Picked", "Distorted bass"], Lead = ["Saw lead", "Fuzz guitar", "Organ"], Chords = ["Fuzz guitar"], Kits = ["Acoustic"],
            Form = [new("Verse", 8), new("Chorus", 8, 'B') { Centre = 6 }, new("Verse", 8), new("Chorus", 8, 'B') { Centre = 6 }, new("Solo", 8, 'S') { Fresh = true, Centre = 7, Full = 1.7f }],
        },
        Base with
        {
            Name = "Blues", About = "Twelve bars, three chords and a shuffle", Scales = [12], Progressions = [[0]], Bpm = 92, Pace = 0.9f, Swing = 0.55f, Voicing = Seventh,
            Strum = [4, 12], Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Walk = [0, 0, 4, 4, 5, 5, 4, 4], Strong = [0, 4, 6, 7], Between = [2, 3, 5], Run = true, Slides = 0.25f,
            Beat = [(K, "x.......x......."), (S, "....x.......x..."), (D, "x.xxx.xxx.xxx.xx")],
            Bass = ["Upright bass", "Picked"], Lead = ["Reed", "Fuzz guitar", "Clean guitar"], Chords = ["Organ", "Electric piano"], Kits = ["Acoustic"],
            // Twelve bars: a line, the same line over another chord, and an answer. Each leaves two bars open.
            Form = [new("First line", 4) { Full = 1.6f, Chords = [0, 0, 0, 0], Rest = "xx.." }, new("Same again", 4) { Chords = [3, 3, 0, 0], Rest = "xx.." }, new("Answer", 4, 'B') { Full = 1.6f, Chords = [4, 3, 0, 4], Rest = "xxx." }],
            ChordEvery = 1, Cadence = true, Blue = true, Walking = Walking.UpToChange,
        },
        Base with
        {
            Name = "Jazz", About = "Walking bass, brushed cymbals, long lines", Scales = [2, 8], Progressions = [[1, 4, 0, 5, 1, 4, 0, 0], [0, 5, 1, 4, 0, 5, 1, 0], [0, 3, 2, 5, 1, 4, 0, 0]], Bpm = 132, Pace = 0.9f, Drums = 1, Swing = 0.6f, Voicing = [2, 4, 6, 8],
            Strum = [0, 6], Pulse = [0, 4, 8, 12], Walk = [0, 2, 4, 5], Strong = [2, 4, 6, 8], Run = true, Lengths = [6, 8, 8, 16], Fill = 0.5f,
            Beat = [(D, "x...x.x.x...x.x."), (H, "....x.......x..."), (K, "o.........o....."), (R, "......o.......o.")],
            Bass = ["Upright bass"], Lead = ["Reed", "Electric piano", "Flute", "Clean guitar"], Chords = ["Electric piano", "Clean guitar"], Kits = ["Acoustic", "Minimal"],
            // Thirty-two bars, AABA, played as written and then as a solo. The bass has the root, so the chords leave it out.
            Form =
            [
                new("Theme", 8), new("Theme", 8), new("Bridge", 8, 'B') { Chords = [2, 2, 5, 5, 1, 1, 4, 4], Centre = 6 }, new("Theme", 8),
                new("Solo", 8, 'S') { Fresh = true }, new("Solo", 8, 'S') { Fresh = true, Centre = 6 }, new("Bridge solo", 8, 'T') { Chords = [2, 2, 5, 5, 1, 1, 4, 4], Fresh = true, Centre = 7 }, new("Theme", 8),
            ],
            ChordEvery = 1, Cadence = true, Walking = Walking.Always,
        },
        Base with
        {
            Name = "Country", About = "Boom-chick guitar and an easy tune", Scales = [2, 12], Progressions = [[0, 0, 3, 3, 0, 4, 0, 0], [0, 0, 3, 0, 0, 4, 4, 0]], Bpm = 108,
            Strum = [4, 12], Pulse = [0, 8], Walk = [0, 4], Run = true, Slides = 0.3f, Beat = [(K, "x.......x......."), (R, "....x.......x..."), (H, "..xx..xx..xx..xx")],
            Bass = ["Upright bass", "Picked"], Lead = ["Fiddle", "Clean guitar", "Plucked string"], Chords = ["Clean guitar"], Kits = ["Acoustic"],
            Form = [new("Verse", 8), new("Verse", 8), new("Chorus", 8, 'B') { Chords = [3, 3, 0, 0, 4, 4, 0, 0], Centre = 6 }, new("Break", 8, 'S') { Fresh = true, Full = 1.6f }],
            ChordEvery = 1, Cadence = true, Walking = Walking.UpToChange,
        },
        Base with
        {
            Name = "Funk", About = "Everything on the one", Scales = [4, 12], Progressions = [[0]], Bpm = 104, Pace = 0.6f, Voicing = Seventh, Grid = 1,
            Strum = [2, 3, 6, 10, 11, 14], Pulse = [0, 3, 6, 7, 10, 14], Walk = [0, 0, 7, 4, 6, 7], Lengths = [2, 3, 4, 6], Fill = 0.2f,
            Beat = [(K, "x..x..x...x....."), (S, "....x..o.o..x..o"), (H, "xxxxxxxxxxxxxx.x"), (O, "..............x.")],
            Bass = ["Rubber", "Picked"], Lead = ["Brass", "Square lead", "Reed"], Chords = ["Clean guitar", "Electric piano"], Kits = ["Acoustic", "808"],
            // One chord until the bridge takes it up a fourth
            Form = [new("Groove", 8) { Rest = "x." }, new("Groove", 8), new("Bridge", 8, 'B') { Chords = [3] }, new("Drum break", 4, 'A', "lcb")], Repeats = "aaab",
        },
        Base with
        {
            Name = "Hip-hop", About = "Dusty, laid-back beats", Scales = [3, 4], Progressions = [[0, 5, 3, 4], [0, 3], [0, 6, 5, 4]], Bpm = 86, Swing = 0.45f, Voicing = Seventh, Wet = 0.5f,
            Strum = [0, 7], Pulse = [0, 3, 10], Walk = [0, 0, 4], Fill = 0.2f, Beat = [(K, "x..x......x....."), (S, "....x.......x..."), (H, "x.x.x.xxx.x.x.x.")], Decay = 0.65f, Extra = [R, B],
            Bass = ["Sub bass", "Rubber"], Lead = ["Electric piano", "Flute", "Bell"], Chords = ["Electric piano", "Soft pad"], Kits = ["Lo-fi", "808"],
            Form = [new("Verse", 8, 'A', "l"), new("Hook", 8, 'B'), new("Verse", 8, 'A', "l"), new("Hook", 8, 'B'), new("Beat drops out", 4, 'B', "d")], Repeats = "aaab", ChordEvery = 1,
        },
        Base with
        {
            Name = "Classical", About = "A waltz for strings", Scales = [2, 8], Progressions = [[0, 3, 4, 0], [0, 5, 1, 4], [0, 4, 5, 3]], Bpm = 150, Pace = 0.8f, Notes = 0.45f, Drums = 0, Steps = 12, Fills = false, Wet = 0.8f, Attack = 0.15f,
            Strum = [4, 8], Pulse = [0], Run = true, Lengths = [8, 16, 16, 24], Fill = 0.5f, Core = [Bass, Lead, Chords],
            Beat = [(K, "x..........."), (H, "....x...x...")],
            Bass = ["Upright bass", "Strings"], Lead = ["Fiddle", "Flute", "Strings"], Chords = ["Strings", "Plucked string"], Kits = ["Cavern"],
            // A question that stops on the fifth, an answer that comes home, something else, and the first tune again
            Form =
            [
                new("Theme", 8) { Chords = [0, 3, 0, 4, 0, 3, 4, 0] }, new("Theme", 8) { Chords = [0, 3, 0, 4, 0, 3, 4, 0] },
                new("Middle part", 8, 'B') { Chords = [4, 0, 4, 0, 5, 1, 4, 4], Centre = 6 }, new("Theme", 8) { Chords = [0, 3, 0, 4, 0, 3, 4, 0] },
            ],
            ChordEvery = 1, Cadence = true,
        },
        Base with
        {
            Name = "House", About = "Four to the floor with warm chords", Scales = [3, 4], Progressions = [[0, 5, 2, 6], [0, 3], [0, 6, 5, 6]], Bpm = 123, Voicing = Seventh, Wet = 0.55f, Extra = [R, B, T],
            Strum = [0, 3, 6, 10, 13], Pulse = [2, 6, 10, 14], Fill = 0.2f, Beat = [(K, "x...x...x...x..."), (C, "....x.......x..."), (O, "..x...x...x...x."), (H, "x..xx..xx..xx..x")],
            Bass = ["Rubber", "Sub bass"], Lead = ["Pluck", "Electric piano", "Organ"], Chords = ["Stab", "Organ", "Electric piano"], Kits = ["909"],
            Form = [new("Groove", 8, 'A', "l"), new("Groove", 8), new("Breakdown", 8, 'B', "kb"), new("Build", 4, 'B', "kb") { Build = true }, new("Drop", 16)], Repeats = "aaab",
        },
        Base with
        {
            Name = "Techno", About = "Dark, driving and hypnotic", Scales = [10, 3, 6], Progressions = [[0]], Bpm = 134, Pace = 0.3f, Notes = 0.5f, Voicing = Fifth, Wet = 0.6f, Grid = 1, Extra = [R, B, U, T], Drones = 0.3f,
            Strum = [3, 11], Pulse = [2, 3, 6, 7, 10, 11, 14, 15], Strong = [0, 0, 1, 4], Between = [0, 2, 7], Lengths = [2, 3], Beat = [(K, "x...x...x...x..."), (O, "..x...x...x...x."), (C, "............x..."), (H, "xxxxxxxxxxxxxxxx")],
            Bass = ["Acid", "Sub bass", "Reese growl"], Lead = ["Acid", "Pluck", "Glass"], Chords = ["Stab"], Kits = ["909", "Industrial"],
            // Layers come and go; the notes hardly change
            Form = [new("Kick and bass", 8, 'A', "lc"), new("Another layer", 8, 'A', "c"), new("Everything", 16), new("No kick", 4, 'A', "kb"), new("Everything", 16), new("Stripped down", 8, 'A', "l")], Repeats = "aaaa",
        },
        Base with
        {
            Name = "Trance", About = "Rolling bass and bright, rushing arpeggios", Scales = [3], Progressions = [[0, 5, 2, 6], [5, 6, 0, 0], [0, 3, 5, 6]], Bpm = 138, Notes = 0.7f, Wet = 0.8f, Grid = 1, Decay = 0.9f, Attack = 0.35f,
            Pulse = [1, 2, 3, 5, 6, 7, 9, 10, 11, 13, 14, 15], Strong = [0, 4, 7, 9], Between = [2, 4, 7], Lengths = [3], Fill = 0.8f, Core = [Bass, Drums, Lead], LeadHigher = 4,
            Beat = [(K, "x...x...x...x..."), (C, "....x.......x..."), (O, "..x...x...x...x.")],
            Bass = ["Reese growl", "Rubber"], Lead = ["Saw lead", "Pluck"], Chords = ["Strings", "Soft pad"], Kits = ["909"],
            Form = [new("Groove", 8, 'A', "c"), new("Melody", 16), new("Breakdown", 8, 'B', "db") { Full = 0.6f }, new("Build", 8, 'B', "kb") { Build = true }, new("Climax", 16, 'B')], Repeats = "aaab", ChordEvery = 2,
        },
        Base with
        {
            Name = "Drum & bass", About = "Fast broken beats over deep bass", Scales = [3, 4], Progressions = [[0, 5], [0, 3], [0, 6, 5, 6]], Bpm = 174, Pace = 0.3f, Voicing = Seventh, Wet = 0.7f, Attack = 0.5f, Decay = 0.9f, Extra = [R, B],
            Pulse = [0, 6, 10], Walk = [0, 0, 6], Lengths = [6, 8, 16], Fill = 0.15f, Beat = [(K, "x.........x....."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x."), (R, "......o..o.....o")],
            Bass = ["Reese growl", "Sub bass"], Lead = ["Glass", "Pluck", "Electric piano"], Chords = ["Soft pad", "Strings"], Kits = ["Acoustic", "909"],
            Form = [new("Roller", 16), new("Breakdown", 8, 'B', "db"), new("Build", 4, 'B', "kb") { Build = true }, new("Drop", 16, 'A')], Repeats = "aaab",
        },
        Base with
        {
            Name = "Gabber", About = "Very fast, very distorted, very Rotterdam", Scales = [10, 3, 8], Progressions = [[0, 0, 1, 0], [0, 0, 5, 6], [0]], Bpm = 185, Notes = 0.6f, Voicing = Fifth, Wet = 0.2f, Decay = 0.25f,
            Strum = [0, 3, 6, 8, 11, 14], Pulse = [2, 6, 10, 14], Strong = [0, 0, 7], Between = [1, 2, 4], Lengths = [4, 6], Fill = 0.55f, Core = [Bass, Drums, Lead],
            Beat = [(K, "x...x...x...x..."), (O, "..x...x...x...x."), (C, "....x.......x..."), (X, "x...............")], CrashEvery = 8,
            Bass = ["Distorted bass"], Lead = ["Hoover"], Chords = ["Stab", "Hoover"], Kits = ["Industrial"],
            Form = [new("Kicks", 4, 'A', "l"), new("Riff", 16), new("Breakdown", 8, 'B', "d"), new("Build", 4, 'B', "k") { Build = true }, new("Hard part", 16, 'B')], Repeats = "aaab", ChordEvery = 1,
        },
        Base with
        {
            Name = "Synthwave", About = "Neon lights and a night drive", Scales = [3], Progressions = [[0, 5, 2, 6], [5, 6, 0, 0], [0, 2, 6, 3]], Bpm = 100, Wet = 0.8f, Attack = 0.4f, Decay = 0.9f, LeadHigher = 2,
            Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Lengths = [6, 8, 16, 24], Fill = 0.25f, Beat = [(K, "x...x...x...x..."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x.")],
            Bass = ["Rubber", "Acid"], Lead = ["Square lead", "Saw lead"], Chords = ["Brass", "Strings"], Kits = ["808", "Classic"],
            Form = [new("Intro", 4, 'A', "l"), new("Verse", 8), new("Chorus", 8, 'B') { Full = 1.4f }, new("Verse", 8), new("Chorus", 8, 'B') { Full = 1.4f }, new("Break", 8, 'C', "kb")], ChordEvery = 1,
        },

        // ---- Around the world
        Base with
        {
            Name = "Reggae", About = "One drop, offbeat chords and a bass that sings", World = true, Scales = [3, 2, 4], Progressions = [[0, 3], [0, 4, 3, 0], [0, 6]], Bpm = 146, Wet = 0.6f, Decay = 0.25f,
            Strum = [4, 12], Pulse = [0, 4, 6, 10, 12], Walk = [0, 2, 4, 4, 2], Lengths = [8, 12, 16], Fill = 0.18f, Beat = [(K, "........x......."), (R, "........x......."), (H, "x...x.x.x...x.x."), (O, "..............o.")],
            Bass = ["Sub bass", "Rubber"], Lead = ["Reed", "Organ", "Clean guitar"], Chords = ["Organ", "Clean guitar"], Kits = ["Acoustic"], Core = [Bass, Drums, Chords],
            Form = [new("Verse", 8) { Rest = "x." }, new("Verse", 8) { Rest = "x." }, new("Chorus", 8, 'B'), new("Drum and bass", 4, 'A', "lc")], Repeats = "abab",
        },
        Base with
        {
            Name = "Dub", About = "Reggae taken apart, with echoes everywhere", World = true, Scales = [3, 4], Progressions = [[0], [0, 3]], Bpm = 140, Pace = 0.3f, Notes = 0.25f, Wet = 1.3f, Decay = 0.25f, Extra = [R, B, T],
            Strum = [4], Pulse = [0, 6, 8, 14], Walk = [0, 0, 4, 2], Lengths = [6, 12], Fill = 0.08f, Beat = [(K, "........x......."), (R, "........x..o...."), (H, "x...x...x...x.o.")],
            Bass = ["Sub bass"], Lead = ["Reed", "Whistle", "Pluck"], Chords = ["Stab", "Organ"], Kits = ["Cavern", "808"],
            // The mixing desk is the instrument: parts drop out and come back
            Form = [new("Riddim", 4), new("Drum and bass", 8, 'A', "lc"), new("Riddim", 4), new("Bass away", 4, 'A', "b"), new("Just echoes", 4, 'A', "bd"), new("Riddim", 8), new("Drums alone", 4, 'A', "bc")], Repeats = "aaab",
        },
        Base with
        {
            Name = "Irish jig", About = "A tumbling dance tune in six-eight", World = true, Scales = [2, 4, 12], Progressions = [[0, 0, 3, 4, 0, 0, 4, 0], [0, 0, 4, 4, 0, 3, 4, 0], [0, 3, 0, 4, 0, 3, 4, 0]], Bpm = 172, Pace = 0.8f, Notes = 0.5f, Drums = 1, Steps = 12, Beats = 6, Voicing = Fifth,
            Strum = [0, 6], Pulse = [0, 6], Walk = [0, 4], Run = true, Strong = [0, 2, 4, 7], Lengths = [7], Fill = 0.95f, Core = [Lead, Drums], Fills = false,
            Beat = [(L, "x..o..x..o.."), (R, "..o.x...o.x.")],
            Bass = ["Upright bass", "Soft pad"], Lead = ["Fiddle", "Flute"], Chords = ["Clean guitar", "Accordion"], Kits = ["Acoustic"], Drones = 0.25f,
            // Two parts, each played twice, the second one higher. Three times round and on to the next tune.
            Form = [new("First part", 8), new("First part again", 8), new("Second part", 8, 'B') { Centre = 6 }, new("Second part again", 8, 'B') { Centre = 6 }],
            Rounds = 3, ChordEvery = 1, FlatSeven = true, Cadence = true,
        },
        Base with
        {
            Name = "Irish reel", About = "Fiddle and flute at full tilt", World = true, Scales = [2, 4, 12], Progressions = [[0, 0, 3, 4, 0, 0, 4, 0], [0, 0, 4, 4, 0, 3, 4, 0], [0, 3, 0, 4, 0, 3, 4, 0]], Bpm = 104, Pace = 0.8f, Notes = 0.5f, Drums = 1, Voicing = Fifth, Grid = 1, Swing = 0.15f,
            Strum = [0, 4, 8, 12], Pulse = [0, 8], Walk = [0, 4], Run = true, Strong = [0, 2, 4, 7], Lengths = [4], Fill = 0.92f, Core = [Lead, Drums], Fills = false,
            Beat = [(L, "x...x...x...x..."), (R, "..x..ox...x..ox.")],
            Bass = ["Upright bass", "Soft pad"], Lead = ["Fiddle", "Flute"], Chords = ["Clean guitar", "Accordion"], Kits = ["Acoustic"], Drones = 0.2f,
            // Two parts, each played twice, the second one higher. Three times round and on to the next tune.
            Form = [new("First part", 8), new("First part again", 8), new("Second part", 8, 'B') { Centre = 6 }, new("Second part again", 8, 'B') { Centre = 6 }],
            Rounds = 3, ChordEvery = 1, FlatSeven = true, Cadence = true,
        },
        Base with
        {
            Name = "Gamelan", About = "Interlocking bronze from Java and Bali", World = true, Scales = [39, 38], Progressions = [[0]], Bpm = 92, Pace = 0.1f, Notes = 0.5f, Drums = 1, Voicing = None, Grid = 1, Wet = 1f, Fills = false,
            Strum = [0, 2, 4, 6, 8, 10, 12, 14], Pulse = [0, 4, 8, 12], Strong = [0, 2, 3, 5], Between = [1, 4, 6], Lengths = [3], Fill = 0.75f, Core = [Lead, Chords, Bass, Drums], Decay = 0.6f, LeadHigher = 5, Higher = 3,
            Beat = [(L, "x" + new string('.', 63)), (B, "............x..."), (T, "........................x.......................x..............."), (R, "x...x...x...x...")],
            Bass = ["Sub bass", "Metal bars"], Lead = ["Metal bars", "Bell"], Chords = ["Bell", "Metal bars", "Glass"], Kits = ["Cavern"],
            // A core melody of sixteen beats, closed by the great gong. The higher the instrument, the more notes it plays around it.
            Form = [new("Core melody", 8) { Full = 0.5f }, new("Interlocking", 16), new("Second melody", 8, 'B') { Full = 0.5f }, new("Interlocking", 16, 'B')], Layered = true,
        },
        Base with
        {
            Name = "Hindustani", About = "A raga over tanpura and tabla", World = true, Scales = [4, 10, 27, 29, 26, 20, 11], Progressions = [[0]], Bpm = 84, Pace = 0.1f, Notes = 0.4f, Drums = 1, Voicing = None, Drones = 1f, Wet = 0.8f, Fills = false,
            Run = true, Lengths = [6, 8, 16, 24], Slides = 0.5f, Fill = 0.4f, Core = [Lead, Drone1, Drone2, Drums], Pulse = [], HeldBass = false,
            Beat = [(L, "x.x.x.x.x.x.x.x.x.........x.x.x."), (R, "x.x.x.x.x.x.x.x.x.x.x.x.x.x.x.x."), (U, "...o...o...o...o...o...o...o..oo")],
            Bass = ["Sub bass"], Lead = ["Sitar", "Flute", "Fiddle"], Chords = ["Soft pad"], Kits = ["Acoustic"],
            // The raga is explored without tabla, low notes first; then the tabla brings a cycle of sixteen beats
            Form =
            [
                new("Alap", 8, 'X', "d") { Centre = 0, Full = 0.45f, Fresh = true }, new("Jor", 8, 'Y', "d") { Centre = 4, Fresh = true },
                new("Gat", 8) { Full = 1.4f }, new("Gat", 8) { Full = 1.4f, Tihai = true }, new("Improvising", 16, 'Z') { Centre = 6, Full = 1.3f, Fresh = true, Tihai = true }, new("Gat", 8) { Full = 1.4f }, new("Jhala", 8, 'J') { Centre = 7, Full = 2.2f, Fresh = true, Tihai = true },
            ],
            Cadence = true,
        },
        Base with
        {
            Name = "Flamenco", About = "Handclaps in twelve and fiery runs", World = true, Scales = [10, 19], Progressions = [[3, 2, 1, 0], [0, 1, 0, 1], [0, 1, 2, 1]], Bpm = 116, Pace = 0.8f, Notes = 0.5f, Steps = 12, Beats = 3, Grid = 1, Fills = false,
            Strum = [0, 3, 6, 8, 10], Pulse = [0, 6], Run = true, Lengths = [3, 4, 6], Fill = 0.45f, Core = [Lead, Chords, Drums], Decay = 0.35f,
            Beat = [(C, "x..x..x.x.x."), (R, ".o..o..o.o.o"), (L, "x.....x.....")],
            Bass = ["Upright bass"], Lead = ["Plucked string", "Clean guitar"], Chords = ["Clean guitar", "Plucked string"], Kits = ["Acoustic"],
            Form = [new("Compás", 4, 'A', "l"), new("Falseta", 8) { Fresh = true }, new("Song", 8, 'B'), new("Compás", 4, 'A', "l"), new("Falseta", 8, 'C') { Fresh = true, Full = 1.5f }], ChordEvery = 1, Cadence = true,
        },
        Base with
        {
            Name = "Arabic", About = "Maqam melodies over a darbuka", World = true, Scales = [19, 23, 22, 21], Progressions = [[0]], Bpm = 104, Pace = 0.2f, Notes = 0.45f, Voicing = None, Drones = 0.5f, Wet = 0.6f, Fills = false,
            Run = true, Lengths = [4, 6, 8, 12], Slides = 0.3f, Fill = 0.5f, Core = [Lead, Drums, Bass], Pulse = [0, 6, 8], Walk = [0, 0, 0],
            Beat = [(L, "x......xx......."), (R, "..x..x....x.x.xx"), (U, "..x...x.....x...")],
            Bass = ["Upright bass", "Picked"], Lead = ["Plucked string", "Reed", "Fiddle"], Chords = ["Strings"], Kits = ["Acoustic"],
            // The path of a maqam: around the home note, up to its turning note and beyond, and back down
            Form = [new("Taqsim", 4, 'X', "d") { Centre = 0, Full = 0.6f, Fresh = true }, new("Around home", 8) { Centre = 1 }, new("Climbing", 8, 'B') { Centre = 4 }, new("At the top", 8, 'C') { Centre = 7 }, new("Coming home", 8) { Centre = 1 }], Cadence = true,
        },
        Base with
        {
            Name = "Klezmer", About = "Laughing and crying at a wedding", World = true, Scales = [19, 21, 8], Progressions = [[0, 0, 3, 0, 0, 3, 6, 0], [0, 0, 6, 6, 3, 3, 6, 0]], Bpm = 126, Pace = 0.6f, Notes = 0.5f,
            Strum = [2, 6, 10, 14], Pulse = [0, 4, 8, 12], Walk = [0, 4], Run = true, Lengths = [6, 8, 12], Slides = 0.3f, Fill = 0.65f, Core = [Lead, Bass, Drums], Decay = 0.3f,
            Beat = [(K, "x...x...x...x..."), (S, "..x...x...x...xo"), (X, "............o...")],
            Bass = ["Upright bass"], Lead = ["Reed", "Fiddle"], Chords = ["Accordion"], Kits = ["Acoustic"],
            Form = [new("First part", 8), new("First part again", 8), new("Second part", 8, 'B') { Centre = 6 }, new("Second part again", 8, 'B') { Centre = 6 }], Rounds = 3, ChordEvery = 1, Cadence = true,
        },
        Base with
        {
            Name = "Bossa nova", About = "Soft and swaying, by the sea", World = true, Scales = [2, 4], Progressions = [[0, 0, 1, 1, 4, 4, 0, 0], [0, 5, 1, 4, 2, 5, 1, 0]], Bpm = 126, Pace = 0.7f, Notes = 0.35f, Drums = 1, Voicing = Seventh, Wet = 0.5f, Fills = false,
            Strum = [0, 6, 12], Pulse = [0, 6, 8, 14], Walk = [0, 4, 4, 0], Run = true, Lengths = [8, 12, 16], Fill = 0.35f, Beat = [(R, "x..x..x...x..x.."), (H, "x.x.x.x.x.x.x.x."), (K, "x.....xxx.....xx")],
            Bass = ["Upright bass"], Lead = ["Flute", "Clean guitar", "Whistle"], Chords = ["Clean guitar"], Kits = ["Acoustic", "Minimal"],
            Form = [new("Theme", 8), new("Theme", 8), new("Bridge", 8, 'B') { Chords = [3, 3, 2, 2, 1, 1, 4, 4], Centre = 5 }, new("Theme", 8)], ChordEvery = 1, Cadence = true,
        },
        Base with
        {
            Name = "Salsa", About = "Clave, cowbell and a rolling montuno", World = true, Scales = [4, 3, 2], Progressions = [[0, 3, 4, 3], [0, 3], [1, 4, 0, 0]], Bpm = 184, Pace = 0.8f, Notes = 0.45f, Voicing = Triad,
            Strum = [0, 3, 6, 10, 12, 14], Pulse = [6, 12], Walk = [4, 0], Lengths = [4, 6, 8], Fill = 0.35f, Core = [Bass, Drums, Chords], Decay = 0.35f,
            Beat = [(R, "..x.x...x..x..x."), (B, "x...x.xxx...x.xx"), (U, "......xx......xx"), (H, "x.xxx.xxx.xxx.xx")],
            Bass = ["Upright bass", "Rubber"], Lead = ["Brass", "Flute"], Chords = ["Electric piano", "Organ"], Kits = ["Acoustic"],
            // A song, then the montuno, where a call is answered over and over. Bass and piano reach each chord a beat early.
            Form = [new("Song", 8), new("Song", 8), new("Call and answer", 16, 'B') { Rest = "x." }, new("Brass", 8, 'C') { Full = 1.8f }, new("Call and answer", 8, 'B') { Rest = "x." }], ChordEvery = 1, Ahead = 12,
        },
        Base with
        {
            Name = "Afrobeat", About = "Interlocking guitars and a groove that never stops", World = true, Scales = [4, 6], Progressions = [[0]], Bpm = 110, Pace = 0.2f, Notes = 0.4f, Voicing = None, Extra = [B, U, T],
            Strum = [0, 3, 4, 7, 10, 12, 14], Pulse = [0, 3, 6, 10, 12], Walk = [0, 0, 4, 6, 4], Lengths = [4, 6, 12], Fill = 0.25f, Core = [Bass, Drums, Chords], Decay = 0.3f,
            Beat = [(K, "x.....x...x....."), (S, "....x..o..o.x..."), (H, "x.xxx.xxx.xxx.xx"), (B, "x..x..x...x.x...")],
            Bass = ["Picked", "Rubber"], Lead = ["Brass", "Reed", "Organ"], Chords = ["Clean guitar"], Kits = ["Acoustic"],
            Form = [new("Groove", 8, 'A', "l"), new("Horns", 8) { Rest = "xx.." }, new("Solo", 16, 'S') { Fresh = true, Full = 1.4f }, new("Horns", 8) { Rest = "xx.." }], Repeats = "abab",
        },
        Base with
        {
            Name = "Kora", About = "Rippling strings from West Africa", World = true, Scales = [2, 11], Progressions = [[0, 0, 3, 3], [0, 4, 3, 0]], Bpm = 108, Pace = 0.6f, Notes = 0.55f, Drums = 1, Voicing = None, Grid = 1, Wet = 0.7f, Fills = false,
            Strum = [0, 3, 6, 9, 12, 14], Pulse = [0, 6, 8, 14], Walk = [0, 4, 0, 4], Run = true, Lengths = [4, 6], Fill = 0.65f, Core = [Lead, Chords, Bass],
            Beat = [(R, "x..x..x...x.x..."), (L, "x.......x.......")],
            Bass = ["Upright bass"], Lead = ["Plucked string"], Chords = ["Plucked string", "Clean guitar"], Kits = ["Acoustic", "Minimal"],
            // A steady pattern, broken by quick runs from the top
            Form = [new("Kumbengo", 8), new("Birimintingo", 4, 'B') { Falls = true, Fresh = true }], Repeats = "aaab", ChordEvery = 1,
        },
        Base with
        {
            Name = "Ethio-jazz", About = "Smoky pentatonics from Addis Ababa", World = true, Scales = [32, 37, 36, 33], Progressions = [[0]], Bpm = 100, Pace = 0.2f, Notes = 0.4f, Steps = 12, Beats = 6, Voicing = None, Wet = 0.7f, Fills = false,
            Strum = [0, 4, 6, 10], Pulse = [0, 4, 6, 10], Walk = [0, 2, 0, 3], Run = true, Lengths = [4, 6, 12], Slides = 0.2f, Fill = 0.45f,
            Beat = [(K, "x.....x..x.."), (S, "...x.....x.o"), (D, "x.xx.xx.xx.x")],
            Bass = ["Upright bass"], Lead = ["Reed", "Brass", "Organ"], Chords = ["Electric piano", "Organ"], Kits = ["Acoustic"],
            Form = [new("Theme", 8), new("Theme", 8), new("Solo", 16, 'S') { Fresh = true, Centre = 5, Full = 1.3f }, new("Groove", 4, 'A', "l")], Cadence = true,
        },
        Base with
        {
            Name = "Japanese", About = "Koto and flute with room to breathe", World = true, Scales = [32, 33, 35], Progressions = [[0]], Bpm = 72, Pace = 0.2f, Notes = 0.25f, Drums = 1, Voicing = None, Wet = 1f, Fills = false,
            Strum = [0, 6, 8], Pulse = [0], Run = true, Lengths = [8, 12, 24], Slides = 0.15f, Fill = 0.25f, Core = [Lead, Chords],
            Beat = [(L, "x............o.."), (R, "........o.....o.")], Decay = 0.7f,
            Bass = ["Upright bass", "Sub bass"], Lead = ["Flute", "Plucked string"], Chords = ["Plucked string"], Kits = ["Cavern"], Drones = 0.2f,
            // Jo, ha, kyu: a slow start, an opening out, a rush to the end, and quiet
            Form = [new("Jo, slow", 8) { Full = 0.5f }, new("Ha, opening", 8, 'B') { Full = 1.4f, Centre = 4 }, new("Kyu, rushing", 4, 'C') { Full = 3f, Centre = 6 }, new("Quiet", 4, 'D', "cbd") { Full = 0.4f, Centre = 0 }], Cadence = true,
        },
        // ---- More Western
        Base with
        {
            Name = "Metal", About = "Distortion, double kick and dark scales", Scales = [10, 3, 8], Progressions = [[0, 0, 1, 0], [0, 5, 6, 0], [0, 0, 5, 1]], Bpm = 152, Notes = 0.5f, Voicing = Fifth, ChordEvery = 1,
            Strum = [0, 2, 3, 4, 6, 7, 8, 10, 11, 12, 14, 15], Pulse = [0, 2, 3, 4, 6, 7, 8, 10, 11, 12, 14, 15], Lengths = [2, 4, 6], Higher = -7, LeadHigher = 7, Decay = 0.25f,
            Beat = [(K, "x.xxx.xxx.xxx.xx"), (S, "....x.......x..."), (D, "x...x...x...x...")],
            Bass = ["Distorted bass"], Lead = ["Fuzz guitar", "Saw lead"], Chords = ["Fuzz guitar"], Kits = ["Acoustic", "Industrial"],
            Form = [new("Riff", 8, 'A', "l"), new("Verse", 8), new("Chorus", 8, 'B') { Centre = 6 }, new("Riff", 4, 'A', "l"), new("Solo", 8, 'S') { Fresh = true, Centre = 7, Full = 2.2f }, new("Chorus", 8, 'B') { Centre = 6 }],
        },
        Base with
        {
            Name = "Punk", About = "Three chords, fast, no solo", Scales = [2, 12], Progressions = [[0, 3, 4, 3], [0, 4, 3, 0], [0, 5, 3, 4]], Bpm = 178, Voicing = Fifth, ChordEvery = 1,
            Strum = [0, 2, 4, 6, 8, 10, 12, 14], Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Fill = 0.25f, Higher = -4, LeadHigher = 3, Decay = 0.3f,
            Beat = [(K, "x.....xxx.....x."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x.")],
            Bass = ["Picked", "Distorted bass"], Lead = ["Fuzz guitar", "Clean guitar"], Chords = ["Fuzz guitar"], Kits = ["Acoustic"],
            Form = [new("Intro", 4, 'A', "l"), new("Verse", 8), new("Chorus", 8, 'B') { Full = 1.6f }, new("Verse", 8), new("Chorus", 8, 'B') { Full = 1.6f }, new("Drums and bass", 4, 'A', "lc")],
        },
        Base with
        {
            Name = "Soul", About = "Warm chords and horns that answer", Scales = [2, 4], Progressions = [[0, 5, 1, 4], [0, 3, 0, 4], [0, 2, 3, 4]], Bpm = 96, Swing = 0.2f, Voicing = Seventh, ChordEvery = 1, Wet = 0.5f,
            Strum = [4, 7, 12], Pulse = [0, 3, 6, 8, 11, 14], Walk = [0, 0, 2, 4, 4, 5], Walking = Walking.UpToChange, Beat = [(K, "x..x....x.x....."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x.")],
            Bass = ["Rubber", "Picked"], Lead = ["Brass", "Reed", "Organ"], Chords = ["Electric piano", "Organ", "Clean guitar"], Kits = ["Acoustic"],
            Form = [new("Verse", 8) { Rest = "x." }, new("Verse", 8) { Rest = "x." }, new("Chorus", 8, 'B') { Full = 1.4f }, new("Bridge", 8, 'C') { Chords = [3, 3, 0, 0, 1, 1, 4, 4], Centre = 5 }],
        },
        Base with
        {
            Name = "Disco", About = "Strings, octaves and a mirror ball", Scales = [3, 4], Progressions = [[0, 5, 6, 0], [0, 3, 6, 2], [0, 6, 5, 4]], Bpm = 118, Voicing = Seventh, ChordEvery = 2, Wet = 0.6f, Extra = [R, B],
            Strum = [2, 3, 6, 10, 11, 14], Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Walk = [0, 7, 0, 7, 0, 7, 0, 7], Fill = 0.3f,
            Beat = [(K, "x...x...x...x..."), (S, "....x.......x..."), (O, "..x...x...x...x."), (H, "xx.xxx.xxx.xxx.x")],
            Bass = ["Rubber", "Picked"], Lead = ["Strings", "Brass"], Chords = ["Clean guitar", "Electric piano"], Kits = ["909", "Acoustic"],
            Form = [new("Verse", 8), new("Chorus", 8, 'B') { Full = 1.5f }, new("Break", 8, 'A', "lc"), new("Build", 4, 'B', "k") { Build = true }, new("Chorus", 16, 'B') { Full = 1.5f }],
        },
        Base with
        {
            Name = "Gospel", About = "Rolling organ, claps and a choir that answers", Scales = [2, 12], Progressions = [[0, 0, 3, 3, 0, 4, 0, 0], [0, 3, 0, 5, 1, 4, 0, 0]], Bpm = 128, Steps = 12, Beats = 6, Voicing = Seventh, ChordEvery = 1, Cadence = true, Blue = true, Wet = 0.7f, Fills = false,
            Strum = [0, 4, 6, 10], Pulse = [0, 4, 6, 10], Walk = [0, 2, 4, 5], Walking = Walking.UpToChange, Run = true, Slides = 0.3f, Decay = 0.7f,
            Beat = [(K, "x.....x..x.."), (C, "...x.....x.."), (H, "x.x.x.x.x.x.")],
            Bass = ["Rubber", "Upright bass"], Lead = ["Organ", "Hollow choir", "Brass"], Chords = ["Organ", "Electric piano"], Kits = ["Acoustic"],
            Form = [new("Verse", 8) { Rest = "x." }, new("Verse", 8) { Rest = "x." }, new("Everyone", 8, 'B') { Centre = 6, Full = 1.3f }, new("Everyone", 8, 'B') { Centre = 6, Full = 1.3f }],
        },
        Base with
        {
            Name = "Bluegrass", About = "Banjo rolls and fiddle tunes", Scales = [2, 12], Progressions = [[0, 0, 3, 3, 0, 0, 4, 0], [0, 3, 0, 4, 0, 3, 4, 0], [0, 0, 6, 6, 0, 0, 4, 0]], Bpm = 144, Drums = 0, ChordEvery = 1, FlatSeven = true, Cadence = true, Rounds = 3, Fills = false,
            Strum = [4, 12], Pulse = [0, 8], Walk = [0, 4], Walking = Walking.UpToChange, Run = true, Grid = 1, Lengths = [3, 4], Fill = 0.8f, Core = [Bass, Lead, Chords],
            Beat = [(R, "....x.......x...")],
            Bass = ["Upright bass"], Lead = ["Plucked string", "Fiddle", "Clean guitar"], Chords = ["Clean guitar", "Plucked string"], Kits = ["Acoustic"],
            Form = [new("First part", 8), new("First part again", 8), new("Second part", 8, 'B') { Centre = 6 }, new("Second part again", 8, 'B') { Centre = 6 }],
        },
        Base with
        {
            Name = "Ska", About = "Upbeat guitar, walking bass, bright horns", Scales = [2, 12, 4], Progressions = [[0, 3, 4, 3], [0, 5, 1, 4], [0, 0, 3, 4]], Bpm = 148, ChordEvery = 1,
            Strum = [2, 6, 10, 14], Pulse = [0, 4, 8, 12], Walk = [0, 2, 4, 5], Walking = Walking.Always, Decay = 0.2f, Fill = 0.35f,
            Beat = [(K, "........x......."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x.")],
            Bass = ["Rubber", "Picked"], Lead = ["Brass", "Reed"], Chords = ["Clean guitar", "Organ"], Kits = ["Acoustic"],
            Form = [new("Horns", 8), new("Verse", 8, 'B') { Rest = "x." }, new("Verse", 8, 'B') { Rest = "x." }, new("Horns", 8), new("Solo", 8, 'S') { Fresh = true, Full = 1.5f }],
        },
        Base with
        {
            Name = "Ragtime", About = "A steady left hand and a crooked right one", Scales = [2], Progressions = [[0, 0, 4, 4, 4, 4, 0, 0], [5, 5, 1, 1, 4, 4, 0, 0], [0, 3, 0, 5, 1, 4, 0, 0]], Bpm = 92, Drums = 0, ChordEvery = 1, Cadence = true, Rounds = 2, Fills = false,
            Strum = [4, 12], Pulse = [0, 8], Walk = [0, 4], Run = true, Grid = 1, Lengths = [2, 4, 6], Fill = 0.55f, Decay = 0.35f, Core = [Bass, Lead, Chords],
            Beat = [(R, "x..x..x.x..x..x.")],
            Bass = ["Electric piano", "Upright bass"], Lead = ["Electric piano"], Chords = ["Electric piano"], Kits = ["Acoustic"],
            Form = [new("First strain", 8), new("First strain again", 8), new("Second strain", 8, 'B') { Centre = 6 }, new("Second strain again", 8, 'B') { Centre = 6 }, new("Trio", 8, 'C') { Chords = [3, 3, 0, 0, 4, 4, 0, 0], Centre = 3 }],
        },
        Base with
        {
            Name = "Dubstep", About = "Half-time drums and a wobbling floor", Scales = [10, 3, 8], Progressions = [[0], [0, 1], [0, 5]], Bpm = 140, Pace = 0.4f, Voicing = Fifth, Wet = 0.7f, Extra = [R, B],
            Strum = [0, 11], Pulse = [0, 3, 6, 8, 11, 14], Walk = [0, 0, 1, 0, 6, 0], Fill = 0.2f, Lengths = [3, 4, 8],
            Beat = [(K, "x.........x....."), (S, "........x......."), (H, "x.x.xxx.x.x.x.xx")],
            Bass = ["Reese growl", "Acid"], Lead = ["Glass", "Square lead", "Whistle"], Chords = ["Stab", "Strings"], Kits = ["808", "Industrial"],
            Form = [new("Intro", 8, 'B', "kb"), new("Build", 4, 'B', "kb") { Build = true }, new("Drop", 16, 'A'), new("Breakdown", 8, 'B', "db"), new("Build", 4, 'B', "kb") { Build = true }, new("Second drop", 16, 'A')], Repeats = "aaab",
        },
        Base with
        {
            Name = "Lo-fi", About = "Soft keys, dusty drums, nowhere to be", Scales = [2, 4], Progressions = [[1, 4, 0, 5], [0, 5, 1, 4], [3, 2, 1, 0]], Bpm = 78, Pace = 0.4f, Notes = 0.3f, Drums = 1, Swing = 0.5f, Voicing = Seventh, ChordEvery = 1, Wet = 0.7f, Fills = false,
            Strum = [0, 10], Pulse = [0, 7, 10], Walk = [0, 4, 0], Fill = 0.2f, Decay = 0.75f, Beat = [(K, "x......x..x....."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.xo")],
            Bass = ["Upright bass", "Sub bass"], Lead = ["Electric piano", "Clean guitar", "Bell", "Flute"], Chords = ["Electric piano", "Clean guitar"], Kits = ["Lo-fi"],
            Form = [new("Chords", 4, 'A', "l"), new("Loop", 16), new("Just keys", 4, 'A', "bdl"), new("Loop", 16, 'B')], Repeats = "aaab",
        },
        Base with
        {
            Name = "UK garage", About = "Skipping drums and chopped chords", Scales = [3, 4], Progressions = [[0, 5], [0, 3, 6, 5], [0, 2]], Bpm = 132, Swing = 0.45f, Voicing = Seventh, Wet = 0.6f, Extra = [R, B],
            Strum = [0, 3, 7, 10], Pulse = [0, 3, 10, 13], Walk = [0, 7, 4, 6], Fill = 0.2f, Decay = 0.25f,
            Beat = [(K, "x.........x....."), (C, "....x.......x..."), (H, "..x..xx...x..xx."), (R, ".......x.x.....x")],
            Bass = ["Sub bass", "Reese growl"], Lead = ["Pluck", "Glass", "Electric piano"], Chords = ["Organ", "Stab", "Electric piano"], Kits = ["909", "808"],
            Form = [new("Groove", 8, 'A', "l"), new("Hook", 8, 'B'), new("Breakdown", 8, 'B', "kb"), new("Groove", 16), new("Drums and bass", 4, 'A', "lc")], Repeats = "aaab",
        },
        Base with
        {
            Name = "Minimalism", About = "Small patterns that shift as you listen", Scales = [2, 11, 4, 12], Progressions = [[0, 5, 3, 4], [0, 3], [0, 2, 5, 3]], Bpm = 126, Pace = 0.2f, Notes = 0.5f, Drums = 0, Voicing = None, ChordEvery = 4, Wet = 0.8f, Fills = false,
            Strum = [0, 2, 3, 5, 6, 8, 10, 11, 13, 14], Pulse = [0, 6, 12], Walk = [0, 0, 4], Grid = 1, Strong = [0, 2, 4, 7], Between = [1, 4, 6, 7], Lengths = [3], Fill = 0.65f, Core = [Lead, Chords],
            Beat = [(R, "x.xx.x.xx.x.x.x.")],
            Bass = ["Strings", "Reed", "Soft pad"], Lead = ["Electric piano", "Metal bars", "Pluck"], Chords = ["Electric piano", "Pluck", "Bell"], Kits = ["Minimal"],
            Form = [new("One pattern", 8, 'A', "bl"), new("Two patterns", 16, 'A', "b"), new("All of it", 16), new("New pattern", 16, 'B'), new("Thinning out", 8, 'B', "c")], Repeats = "aaaa",
        },

        // ---- More from around the world
        Base with
        {
            Name = "Tango", About = "Bandoneon, sharp steps and longing", World = true, Scales = [8], Progressions = [[0, 0, 4, 4, 4, 4, 0, 0], [0, 3, 0, 4, 3, 0, 4, 0]], Bpm = 118, Notes = 0.45f, Drums = 0, ChordEvery = 1, Cadence = true, Fills = false, Wet = 0.5f,
            Strum = [0, 4, 8, 12], Pulse = [0, 4, 8, 12], Walk = [0, 2, 4, 2], Walking = Walking.UpToChange, Run = true, Lengths = [3, 4, 6, 12], Slides = 0.3f, Fill = 0.5f, Decay = 0.25f, Core = [Bass, Lead, Chords],
            Beat = [(K, "x...x...x...x...")],
            Bass = ["Upright bass"], Lead = ["Accordion", "Fiddle"], Chords = ["Electric piano", "Accordion"], Kits = ["Minimal"],
            Form = [new("First part", 8), new("First part again", 8), new("Second part", 8, 'B') { Centre = 6 }, new("Variation", 8, 'S') { Fresh = true, Full = 1.6f }],
        },
        Base with
        {
            Name = "Samba", About = "Carnival drums with a tune on top", World = true, Scales = [2, 4], Progressions = [[0, 5, 1, 4], [0, 0, 1, 4], [0, 3, 2, 5, 1, 4, 0, 0]], Bpm = 102, Voicing = Seventh, ChordEvery = 1, Run = true, Extra = [U],
            Strum = [0, 3, 5, 8, 10, 13], Pulse = [0, 7, 8, 15], Walk = [0, 4, 4, 0], Lengths = [3, 4, 6, 8], Fill = 0.45f, Decay = 0.3f, Fills = false,
            Beat = [(L, "....x.......x..."), (H, "xxxxxxxxxxxxxxxx"), (R, "x.x.xx.x.x.x.xx."), (B, "x.x..x.x..x.x..."), (K, "x..xx..xx..xx..x")],
            Bass = ["Upright bass", "Picked"], Lead = ["Flute", "Plucked string", "Brass"], Chords = ["Clean guitar", "Plucked string"], Kits = ["Acoustic"],
            Form = [new("Drums", 4, 'A', "bcl"), new("Verse", 8) { Rest = "x." }, new("Verse", 8) { Rest = "x." }, new("Everyone", 8, 'B') { Centre = 6 }, new("Everyone", 8, 'B') { Centre = 6 }],
        },
        Base with
        {
            Name = "Cumbia", About = "A shuffling scraper and an accordion", World = true, Scales = [3, 8, 2], Progressions = [[0, 0, 4, 4], [0, 4], [0, 5, 6, 0]], Bpm = 96, ChordEvery = 1, Run = true, Extra = [U, B],
            Strum = [2, 6, 10, 14], Pulse = [0, 8, 12], Walk = [0, 2, 4], Lengths = [4, 6, 8], Fill = 0.45f, Decay = 0.2f,
            Beat = [(K, "x...x...x...x..."), (H, "x.xxx.xxx.xxx.xx"), (R, "..x...x...x...x."), (T, ".............xx.")],
            Bass = ["Upright bass", "Rubber"], Lead = ["Accordion", "Flute", "Reed"], Chords = ["Clean guitar", "Organ"], Kits = ["Acoustic"],
            Form = [new("Tune", 8), new("Song", 8, 'B') { Rest = "x." }, new("Song", 8, 'B') { Rest = "x." }, new("Tune", 8), new("Drums and bass", 4, 'A', "lc")], Repeats = "abab",
        },
        Base with
        {
            Name = "Reggaeton", About = "The dembow beat and a simple hook", World = true, Scales = [3], Progressions = [[0, 5, 2, 6], [5, 6, 0, 0], [0, 3, 5, 4]], Bpm = 94, ChordEvery = 1, Wet = 0.5f, Extra = [B, U],
            Strum = [0, 6, 12], Pulse = [0, 3, 8, 11], Lengths = [3, 4, 6], Fill = 0.3f, Decay = 0.4f,
            Beat = [(K, "x...x...x...x..."), (S, "...x..x....x..x."), (H, "x.x.x.x.x.x.x.x.")],
            Bass = ["Sub bass", "Rubber"], Lead = ["Pluck", "Flute", "Bell"], Chords = ["Soft pad", "Electric piano", "Pluck"], Kits = ["808"],
            Form = [new("Intro", 4, 'B', "db"), new("Hook", 8, 'B'), new("Verse", 8, 'A', "l"), new("Before the hook", 4, 'B', "k"), new("Hook", 8, 'B'), new("Verse", 8, 'A', "c")], Repeats = "aaab",
        },
        Base with
        {
            Name = "Balkan", About = "Brass in seven, three and two and two", World = true, Scales = [19, 21, 17, 8], Progressions = [[0, 0, 3, 0], [0, 6, 0, 6], [0, 3, 6, 0]], Bpm = 144, Notes = 0.5f, Steps = 14, Beats = 6, ChordEvery = 1, Cadence = true, Rounds = 3, Fills = false,
            Strum = [4, 8, 12], Pulse = [0, 6, 10], Walk = [0, 4, 0], Run = true, Lengths = [3, 4, 6], Slides = 0.3f, Fill = 0.7f, Core = [Lead, Bass, Drums], Decay = 0.2f,
            Beat = [(L, "x.....x...x..."), (S, "....x...x...xx"), (H, "x.x.x.x.x.x.x.")],
            Bass = ["Brass", "Upright bass"], Lead = ["Brass", "Reed", "Accordion"], Chords = ["Brass", "Accordion"], Kits = ["Acoustic"],
            Form = [new("First part", 8), new("First part again", 8), new("Second part", 8, 'B') { Centre = 6 }, new("Second part again", 8, 'B') { Centre = 6 }, new("Solo", 8, 'S') { Chords = [0], Fresh = true, Centre = 5 }],
        },
        Base with
        {
            Name = "Polka", About = "Oom-pah and a cheerful accordion", World = true, Scales = [2], Progressions = [[0, 0, 4, 4, 4, 4, 0, 0], [0, 3, 0, 4, 0, 3, 4, 0]], Bpm = 116, ChordEvery = 1, Cadence = true, Rounds = 2,
            Strum = [4, 12], Pulse = [0, 8], Walk = [0, 4], Run = true, Lengths = [3, 4, 6], Fill = 0.65f, Core = [Lead, Bass, Drums], Decay = 0.2f,
            Beat = [(K, "x.......x......."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x.")],
            Bass = ["Brass", "Upright bass"], Lead = ["Accordion", "Reed"], Chords = ["Accordion", "Brass"], Kits = ["Acoustic"],
            Form = [new("First part", 8), new("First part again", 8), new("Second part", 8, 'B') { Centre = 6 }, new("Second part again", 8, 'B') { Centre = 6 }, new("Trio", 8, 'C') { Chords = [3, 3, 0, 0, 4, 4, 0, 0], Centre = 3 }],
        },
        Base with
        {
            Name = "Persian", About = "Quarter tones that climb and return", World = true, Scales = [25, 22, 8], Progressions = [[0]], Bpm = 116, Pace = 0.2f, Notes = 0.45f, Drums = 1, Steps = 12, Beats = 6, Voicing = None, Drones = 0.6f, Wet = 0.6f, Fills = false,
            Run = true, Lengths = [3, 4, 6, 10], Slides = 0.3f, Fill = 0.55f, Core = [Lead, Drums], Pulse = [0, 6], Walk = [0, 0], Cadence = true,
            Beat = [(L, "x.....x....."), (R, "..x.xx..x.xx"), (U, "....x.....x.")],
            Bass = ["Upright bass", "Soft pad"], Lead = ["Metal bars", "Plucked string", "Fiddle", "Flute"], Chords = ["Strings"], Kits = ["Acoustic"],
            Form = [new("Daramad", 8, 'X', "d") { Centre = 0, Full = 0.6f, Fresh = true }, new("Around home", 8) { Centre = 1 }, new("Climbing", 8, 'B') { Centre = 4 }, new("The peak", 8, 'C') { Centre = 7 }, new("Coming down", 8) { Centre = 1 }],
        },
        Base with
        {
            Name = "Carnatic", About = "South Indian song and rhythm in eight beats", World = true, Scales = [31, 30, 20, 11, 5], Progressions = [[0]], Bpm = 92, Pace = 0.1f, Notes = 0.45f, Drums = 1, Voicing = None, Drones = 1f, Wet = 0.6f, Fills = false,
            Run = true, Lengths = [4, 6, 8, 12], Slides = 0.6f, Fill = 0.45f, Core = [Lead, Drone1, Drone2, Drums], Pulse = [], HeldBass = false, Cadence = true,
            Beat = [(L, "x.......x.....x.x.......x..x...."), (U, "..x.x.x...x.x.....x.x.x...x.x.xx"), (R, "x...x...x...x...x.......x.......")],
            Bass = ["Sub bass"], Lead = ["Fiddle", "Plucked string", "Flute"], Chords = ["Soft pad"], Kits = ["Acoustic"],
            Form = [new("Alapana", 8, 'X', "d") { Centre = 1, Full = 0.6f, Fresh = true }, new("Pallavi", 8), new("Pallavi", 8), new("Anupallavi", 8, 'B') { Centre = 6 }, new("Pallavi", 8), new("Improvising", 16, 'S') { Fresh = true, Centre = 5, Full = 1.7f, Tihai = true }, new("Pallavi", 8)],
        },
        Base with
        {
            Name = "Bhangra", About = "Dhol drums from Punjab, made for jumping", World = true, Scales = [12, 10, 4], Progressions = [[0], [0, 0, 6, 0]], Bpm = 94, Pace = 0.4f, Notes = 0.5f, Voicing = None, Swing = 0.5f, ChordEvery = 1, Extra = [C, B],
            Strum = [0, 2, 3, 6, 8, 10, 11, 14], Pulse = [0, 6, 8, 14], Walk = [0, 0, 4, 0], Run = true, Lengths = [4, 6, 8], Slides = 0.3f, Fill = 0.5f, Core = [Drums, Bass, Chords], Decay = 0.25f, Fills = false,
            Beat = [(K, "x.....x.x.....x."), (T, "x..x.xx.x..x.xx."), (R, "..x.x.x...x.x.xx")],
            Bass = ["Sub bass", "Rubber"], Lead = ["Reed", "Flute"], Chords = ["Plucked string"], Kits = ["Acoustic", "808"],
            Form = [new("Dhol", 4, 'A', "bcl"), new("Verse", 8) { Rest = "x." }, new("Chorus", 8, 'B') { Centre = 5 }, new("Dhol and string", 4, 'A', "bl"), new("Verse", 8) { Rest = "x." }, new("Chorus", 8, 'B') { Centre = 5 }], Repeats = "aaab",
        },
        Base with
        {
            Name = "Chinese", About = "Five notes, silk strings and bamboo", World = true, Scales = [5], Progressions = [[0], [0, 3], [0, 4, 3, 0]], Bpm = 76, Pace = 0.3f, Notes = 0.35f, Drums = 0, Voicing = None, Wet = 0.9f, Fills = false, ChordEvery = 4,
            Strum = [0, 6, 8, 14], Pulse = [0, 8], Walk = [0, 3], Run = true, Lengths = [6, 8, 12, 16], Slides = 0.35f, Fill = 0.4f, Core = [Lead, Chords], Decay = 0.6f, Cadence = true, Strong = [0, 3, 5],
            Beat = [(R, "x.......x......."), (B, "x...............")],
            Bass = ["Upright bass", "Soft pad"], Lead = ["Fiddle", "Flute", "Plucked string"], Chords = ["Plucked string"], Kits = ["Minimal", "Cavern"], Drones = 0.2f,
            Form = [new("Opening", 4, 'X', "bd") { Fresh = true, Full = 0.6f }, new("Song", 8), new("Waterfall", 4, 'F') { Falls = true, Fresh = true }, new("Song higher", 8, 'B') { Centre = 5 }, new("Song", 8)],
        },
        Base with
        {
            Name = "Highlife", About = "Sweet, rolling guitars from Ghana and Nigeria", World = true, Scales = [2], Progressions = [[0, 3, 4, 0], [0, 0, 3, 4], [0, 3, 0, 4]], Bpm = 118, Notes = 0.45f, Voicing = None, ChordEvery = 1, Extra = [U, T],
            Strum = [0, 2, 3, 6, 8, 10, 11, 14], Pulse = [0, 6, 8, 12], Walk = [0, 2, 4, 2], Run = true, Lengths = [4, 6, 8], Fill = 0.45f, Core = [Bass, Drums, Chords], Decay = 0.3f,
            Beat = [(K, "x...x...x...x..."), (R, "x..x..x...x.x..."), (H, "x.xxx.xxx.xxx.xx"), (S, "......x.......x.")],
            Bass = ["Rubber", "Picked"], Lead = ["Clean guitar", "Brass", "Reed"], Chords = ["Clean guitar"], Kits = ["Acoustic"],
            Form = [new("Guitars", 4, 'A', "l"), new("Song", 8) { Rest = "x." }, new("Song", 8) { Rest = "x." }, new("Horns", 8, 'B'), new("Guitar solo", 8, 'S') { Fresh = true, Full = 1.5f, Centre = 6 }],
        },
        Base with
        {
            Name = "Amapiano", About = "Shakers, long chords and a talking log drum", World = true, Scales = [3, 4], Progressions = [[0, 5, 3, 4], [0, 3], [5, 6, 0, 0]], Bpm = 112, Pace = 0.4f, Notes = 0.35f, Voicing = Seventh, ChordEvery = 2, Wet = 0.7f, Extra = [R, B],
            Strum = [0, 7, 10], Pulse = [3, 6, 7, 10, 14], Walk = [0, 7, 0, 4, 6], Fill = 0.2f, Decay = 0.7f,
            Beat = [(K, "x...x...x...x..."), (H, "x.xxx.xxx.xxx.xx"), (R, "...x..x....x...."), (O, "..x...x...x...x.")],
            Bass = ["Rubber", "Sub bass"], Lead = ["Electric piano", "Pluck", "Whistle"], Chords = ["Electric piano", "Organ", "Soft pad"], Kits = ["909", "Minimal"],
            Form = [new("Shakers", 8, 'A', "bl"), new("Keys", 8, 'A', "b"), new("Log drum", 16), new("Quiet", 8, 'B', "bk"), new("Log drum", 16, 'B')], Repeats = "aaab",
        },
    ];

    /// <summary>What endless music goes by with this genre, style of playing it and mood. Without a genre that is the mood alone, and ambient.</summary>
    public static Style Of(int genre, int mood, int way = 0) => genre == 0 ? GenreStyle.Play(Mood.All[mood], 0, way)
        : GenreStyle.Play(All[genre], genre, way) is var played && mood > 0 ? Blend(played, Mood.All[mood]) : played;

    /// <summary>The genre keeps its rhythm and instruments; the mood leans on its scales, speed and melodies.</summary>
    private static Style Blend(Style g, Style m)
    {
        static bool Bright(int scale) => Scales.All[scale].Notes.Contains(4) && !Scales.All[scale].Notes.Contains(3);
        static bool Dark(int scale) => Scales.All[scale].Notes.Contains(3) && !Scales.All[scale].Notes.Contains(4);
        bool up = m.Scales.All(Bright), down = m.Scales.All(Dark);
        int[] scales = up ? [.. g.Scales.Where(Bright)] : down ? [.. g.Scales.Where(Dark)] : g.Scales;
        if (scales.Length == 0) scales = g.Voicing!.Length == 0 ? g.Scales : [up ? 2 : 3]; // traditions keep their own scales
        return g with
        {
            Scales = scales, Contour = g.Run ? 0 : m.Contour, Higher = g.Higher + m.Higher / 2,
            Bpm = Math.Clamp((int)(g.Bpm * (1 + (m.Bpm - 90) / 260f)), 45, 200), Notes = Math.Clamp(g.Notes + (m.Notes - 0.35f) * 0.5f, 0.05f, 0.9f),
        };
    }
}
