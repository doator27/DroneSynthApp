namespace DroneSynth.Core;

/// <summary>
/// Kinds of music for endless music to play: each with its own rhythm, bass, bar length, scales and instruments. They follow what is
/// typical of a tradition as far as three synth lines and twelve drums can.
/// </summary>
public static class Genre
{
    private const int K = Groove.Kick, S = Groove.Snare, C = Groove.Clap, H = Groove.Hat, O = Groove.OpenHat, R = Groove.Rim, B = Groove.Bell, L = Groove.LowTom, T = Groove.Tom, U = Groove.HighTom, X = Groove.Crash, D = Groove.Ride;
    private const int Bass = 0, Lead = 1, Chords = 2, Drums = 3, Drone1 = 4, Drone2 = 5;
    private static readonly int[] Triad = [0, 2, 4], Seventh = [0, 2, 4, 6], Fifth = [0, 4], None = [];

    /// <summary>What most genres share: a bass and drums that stay, short notes, no drones and a small room.</summary>
    private static readonly Style Base = new("", "", [2], [[0]], 100, 0.5f, 0.4f, 2)
    {
        Voicing = Triad, Core = [Bass, Drums], Extra = [], Drones = 0f, Wet = 0.35f, Swing = 0f, Fill = 0.35f, Phrases = [32], Lengths = [6, 8, 12], Attack = 0.02f, Decay = 0.5f, Fills = true,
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
        },
        Base with
        {
            Name = "Blues", About = "Twelve bars, three chords and a shuffle", Scales = [12], Progressions = [[0, 0, 0, 0, 3, 3, 0, 0, 4, 3, 0, 4]], Bpm = 92, Pace = 0.9f, Swing = 0.55f, Voicing = Seventh,
            Strum = [4, 12], Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Walk = [0, 0, 4, 4, 5, 5, 4, 4], Strong = [0, 4, 6, 7], Between = [2, 3, 5], Run = true, Slides = 0.25f,
            Beat = [(K, "x.......x......."), (S, "....x.......x..."), (D, "x.xxx.xxx.xxx.xx")],
            Bass = ["Upright bass", "Picked"], Lead = ["Reed", "Fuzz guitar", "Clean guitar"], Chords = ["Organ", "Electric piano"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Jazz", About = "Walking bass, brushed cymbals, long lines", Scales = [2, 4, 9], Progressions = [[1, 4, 0, 5], [0, 5, 1, 4], [2, 5, 1, 4]], Bpm = 132, Pace = 0.9f, Drums = 1, Swing = 0.6f, Voicing = Seventh,
            Strum = [0, 6], Pulse = [0, 4, 8, 12], Walk = [0, 2, 4, 5], Strong = [2, 4, 6, 8], Run = true, Phrases = [32, 64], Lengths = [6, 8, 8, 16], Fill = 0.5f,
            Beat = [(D, "x...x.x.x...x.x."), (H, "....x.......x..."), (K, "o.........o....."), (R, "......o.......o.")],
            Bass = ["Upright bass"], Lead = ["Reed", "Electric piano", "Flute", "Clean guitar"], Chords = ["Electric piano", "Clean guitar"], Kits = ["Acoustic", "Minimal"],
        },
        Base with
        {
            Name = "Country", About = "Boom-chick guitar and an easy tune", Scales = [2, 12], Progressions = [[0, 3, 0, 4], [0, 0, 3, 4], [0, 4, 3, 0]], Bpm = 108,
            Strum = [4, 12], Pulse = [0, 8], Walk = [0, 4], Run = true, Slides = 0.3f, Beat = [(K, "x.......x......."), (R, "....x.......x..."), (H, "..xx..xx..xx..xx")],
            Bass = ["Upright bass", "Picked"], Lead = ["Fiddle", "Clean guitar", "Plucked string"], Chords = ["Clean guitar"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Funk", About = "Everything on the one", Scales = [4, 12], Progressions = [[0], [0, 0, 0, 3]], Bpm = 104, Pace = 0.6f, Voicing = Seventh, Grid = 1,
            Strum = [2, 3, 6, 10, 11, 14], Pulse = [0, 3, 6, 7, 10, 14], Walk = [0, 0, 7, 4, 6, 7], Lengths = [2, 3, 4, 6], Fill = 0.2f,
            Beat = [(K, "x..x..x...x....."), (S, "....x..o.o..x..o"), (H, "xxxxxxxxxxxxxx.x"), (O, "..............x.")],
            Bass = ["Rubber", "Picked"], Lead = ["Brass", "Square lead", "Reed"], Chords = ["Clean guitar", "Electric piano"], Kits = ["Acoustic", "808"],
        },
        Base with
        {
            Name = "Hip-hop", About = "Dusty, laid-back beats", Scales = [3, 4], Progressions = [[0, 5, 3, 4], [0, 3], [0, 6, 5, 4]], Bpm = 86, Swing = 0.45f, Voicing = Seventh, Wet = 0.5f,
            Strum = [0, 7], Pulse = [0, 3, 10], Walk = [0, 0, 4], Fill = 0.2f, Beat = [(K, "x..x......x....."), (S, "....x.......x..."), (H, "x.x.x.xxx.x.x.x.")], Decay = 0.65f, Extra = [R, B],
            Bass = ["Sub bass", "Rubber"], Lead = ["Electric piano", "Flute", "Bell"], Chords = ["Electric piano", "Soft pad"], Kits = ["Lo-fi", "808"],
        },
        Base with
        {
            Name = "Classical", About = "A waltz for strings", Scales = [2, 8], Progressions = [[0, 3, 4, 0], [0, 5, 1, 4], [0, 4, 5, 3]], Bpm = 150, Pace = 0.8f, Notes = 0.45f, Drums = 0, Steps = 12, Fills = false, Wet = 0.8f, Attack = 0.15f,
            Strum = [4, 8], Pulse = [0], Run = true, Phrases = [48, 96], Lengths = [8, 16, 16, 24], Fill = 0.5f, Core = [Bass, Lead, Chords],
            Beat = [(K, "x..........."), (H, "....x...x...")],
            Bass = ["Upright bass", "Strings"], Lead = ["Fiddle", "Flute", "Strings"], Chords = ["Strings", "Plucked string"], Kits = ["Cavern"],
        },
        Base with
        {
            Name = "House", About = "Four to the floor with warm chords", Scales = [3, 4], Progressions = [[0, 5, 2, 6], [0, 3], [0, 6, 5, 6]], Bpm = 123, Voicing = Seventh, Wet = 0.55f, Extra = [R, B, T],
            Strum = [0, 3, 6, 10, 13], Pulse = [2, 6, 10, 14], Fill = 0.2f, Beat = [(K, "x...x...x...x..."), (C, "....x.......x..."), (O, "..x...x...x...x."), (H, "x..xx..xx..xx..x")],
            Bass = ["Rubber", "Sub bass"], Lead = ["Pluck", "Electric piano", "Organ"], Chords = ["Stab", "Organ", "Electric piano"], Kits = ["909"],
        },
        Base with
        {
            Name = "Techno", About = "Dark, driving and hypnotic", Scales = [10, 3, 6], Progressions = [[0]], Bpm = 134, Pace = 0.3f, Notes = 0.5f, Voicing = Fifth, Wet = 0.6f, Grid = 1, Extra = [R, B, U, T], Drones = 0.3f,
            Strum = [3, 11], Pulse = [2, 3, 6, 7, 10, 11, 14, 15], Phrases = [16, 12], Strong = [0, 0, 1, 4], Between = [0, 2, 7], Lengths = [2, 3], Beat = [(K, "x...x...x...x..."), (O, "..x...x...x...x."), (C, "............x..."), (H, "xxxxxxxxxxxxxxxx")],
            Bass = ["Acid", "Sub bass", "Reese growl"], Lead = ["Acid", "Pluck", "Glass"], Chords = ["Stab"], Kits = ["909", "Industrial"],
        },
        Base with
        {
            Name = "Trance", About = "Rolling bass and bright, rushing arpeggios", Scales = [3], Progressions = [[0, 5, 2, 6], [5, 6, 0, 0], [0, 3, 5, 6]], Bpm = 138, Notes = 0.7f, Wet = 0.8f, Grid = 1, Decay = 0.9f, Attack = 0.35f,
            Pulse = [1, 2, 3, 5, 6, 7, 9, 10, 11, 13, 14, 15], Phrases = [16], Strong = [0, 4, 7, 9], Between = [2, 4, 7], Lengths = [3], Fill = 0.8f, Core = [Bass, Drums, Lead], LeadHigher = 4,
            Beat = [(K, "x...x...x...x..."), (C, "....x.......x..."), (O, "..x...x...x...x.")],
            Bass = ["Reese growl", "Rubber"], Lead = ["Saw lead", "Pluck"], Chords = ["Strings", "Soft pad"], Kits = ["909"],
        },
        Base with
        {
            Name = "Drum & bass", About = "Fast broken beats over deep bass", Scales = [3, 4], Progressions = [[0, 5], [0, 3], [0, 6, 5, 6]], Bpm = 174, Pace = 0.3f, Voicing = Seventh, Wet = 0.7f, Attack = 0.5f, Decay = 0.9f, Extra = [R, B],
            Pulse = [0, 6, 10], Walk = [0, 0, 6], Lengths = [6, 8, 16], Fill = 0.15f, Beat = [(K, "x.........x....."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x."), (R, "......o..o.....o")],
            Bass = ["Reese growl", "Sub bass"], Lead = ["Glass", "Pluck", "Electric piano"], Chords = ["Soft pad", "Strings"], Kits = ["Acoustic", "909"],
        },
        Base with
        {
            Name = "Gabber", About = "Very fast, very distorted, very Rotterdam", Scales = [10, 3, 8], Progressions = [[0, 0, 1, 0], [0, 0, 5, 6], [0]], Bpm = 185, Notes = 0.6f, Voicing = Fifth, Wet = 0.2f, Decay = 0.25f,
            Strum = [0, 3, 6, 8, 11, 14], Pulse = [2, 6, 10, 14], Phrases = [16, 32], Strong = [0, 0, 7], Between = [1, 2, 4], Lengths = [4, 6], Fill = 0.55f, Core = [Bass, Drums, Lead],
            Beat = [(K, "x...x...x...x..."), (O, "..x...x...x...x."), (C, "....x.......x..."), (X, "x...............")], CrashEvery = 8,
            Bass = ["Distorted bass"], Lead = ["Hoover"], Chords = ["Stab", "Hoover"], Kits = ["Industrial"],
        },
        Base with
        {
            Name = "Synthwave", About = "Neon lights and a night drive", Scales = [3], Progressions = [[0, 5, 2, 6], [5, 6, 0, 0], [0, 2, 6, 3]], Bpm = 100, Wet = 0.8f, Attack = 0.4f, Decay = 0.9f, LeadHigher = 2,
            Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Lengths = [6, 8, 16, 24], Fill = 0.25f, Beat = [(K, "x...x...x...x..."), (S, "....x.......x..."), (H, "x.x.x.x.x.x.x.x.")],
            Bass = ["Rubber", "Acid"], Lead = ["Square lead", "Saw lead"], Chords = ["Brass", "Strings"], Kits = ["808", "Classic"],
        },

        // ---- Around the world
        Base with
        {
            Name = "Reggae", About = "One drop, offbeat chords and a bass that sings", World = true, Scales = [3, 2, 4], Progressions = [[0, 3], [0, 4, 3, 0], [0, 6]], Bpm = 146, Wet = 0.6f, Decay = 0.25f,
            Strum = [4, 12], Pulse = [0, 4, 6, 10, 12], Walk = [0, 2, 4, 4, 2], Lengths = [8, 12, 16], Fill = 0.18f, Beat = [(K, "........x......."), (R, "........x......."), (H, "x...x.x.x...x.x."), (O, "..............o.")],
            Bass = ["Sub bass", "Rubber"], Lead = ["Reed", "Organ", "Clean guitar"], Chords = ["Organ", "Clean guitar"], Kits = ["Acoustic"], Core = [Bass, Drums, Chords],
        },
        Base with
        {
            Name = "Dub", About = "Reggae taken apart, with echoes everywhere", World = true, Scales = [3, 4], Progressions = [[0], [0, 3]], Bpm = 140, Pace = 0.3f, Notes = 0.25f, Wet = 1.3f, Decay = 0.25f, Extra = [R, B, T],
            Strum = [4], Pulse = [0, 6, 8, 14], Walk = [0, 0, 4, 2], Lengths = [6, 12], Fill = 0.08f, Beat = [(K, "........x......."), (R, "........x..o...."), (H, "x...x...x...x.o.")],
            Bass = ["Sub bass"], Lead = ["Reed", "Whistle", "Pluck"], Chords = ["Stab", "Organ"], Kits = ["Cavern", "808"],
        },
        Base with
        {
            Name = "Irish jig", About = "A tumbling dance tune in six-eight", World = true, Scales = [2, 4, 12], Progressions = [[0, 0, 3, 4], [0, 6, 0, 6], [0, 4, 0, 4]], Bpm = 172, Pace = 0.8f, Notes = 0.5f, Drums = 1, Steps = 12, Beats = 6, Voicing = Fifth,
            Strum = [0, 6], Pulse = [0, 6], Walk = [0, 4], Run = true, Phrases = [48], Strong = [0, 2, 4, 7], Lengths = [7], Fill = 0.95f, Core = [Lead, Drums], Fills = false,
            Beat = [(L, "x..o..x..o.."), (R, "..o.x...o.x.")],
            Bass = ["Upright bass", "Soft pad"], Lead = ["Fiddle", "Flute"], Chords = ["Clean guitar", "Accordion"], Kits = ["Acoustic"], Drones = 0.25f,
        },
        Base with
        {
            Name = "Irish reel", About = "Fiddle and flute at full tilt", World = true, Scales = [2, 4, 12], Progressions = [[0, 0, 3, 4], [0, 6, 0, 6], [0, 3, 0, 4]], Bpm = 104, Pace = 0.8f, Notes = 0.5f, Drums = 1, Voicing = Fifth, Grid = 1, Swing = 0.15f,
            Strum = [0, 4, 8, 12], Pulse = [0, 8], Walk = [0, 4], Run = true, Phrases = [64], Strong = [0, 2, 4, 7], Lengths = [4], Fill = 0.92f, Core = [Lead, Drums], Fills = false,
            Beat = [(L, "x...x...x...x..."), (R, "..x..ox...x..ox.")],
            Bass = ["Upright bass", "Soft pad"], Lead = ["Fiddle", "Flute"], Chords = ["Clean guitar", "Accordion"], Kits = ["Acoustic"], Drones = 0.2f,
        },
        Base with
        {
            Name = "Gamelan", About = "Interlocking bronze from Java and Bali", World = true, Scales = [39, 38], Progressions = [[0]], Bpm = 92, Pace = 0.1f, Notes = 0.5f, Drums = 1, Voicing = None, Grid = 1, Wet = 1f, Fills = false,
            Strum = [0, 4, 8, 12], Pulse = [0, 8], Walk = [0, 3], Phrases = [16, 32], Strong = [0, 2, 3, 5], Between = [1, 4, 6], Lengths = [3], Fill = 0.75f, Core = [Lead, Chords, Bass, Drums], Decay = 0.6f, LeadHigher = 5, Higher = 3,
            Beat = [(L, "x..............."), (B, "........x......."), (R, "..x.x..xx.x.x.x."), (T, "....x..x....x.x.")],
            Bass = ["Sub bass", "Metal bars"], Lead = ["Metal bars", "Bell"], Chords = ["Bell", "Metal bars", "Glass"], Kits = ["Cavern"],
        },
        Base with
        {
            Name = "Hindustani", About = "A raga over tanpura and tabla", World = true, Scales = [4, 10, 27, 29, 26, 20], Progressions = [[0]], Bpm = 84, Pace = 0.1f, Notes = 0.4f, Drums = 1, Voicing = None, Drones = 1f, Wet = 0.8f, Fills = false,
            Run = true, Phrases = [64, 48, 32], Lengths = [6, 8, 16, 24], Slides = 0.5f, Fill = 0.4f, Core = [Lead, Drone1, Drone2, Drums], Pulse = [], HeldBass = false,
            Beat = [(L, "x..xx..x.......x"), (U, "..x...x...x.x.x."), (R, "x.xxx.x.xoxxx.xo")],
            Bass = ["Sub bass"], Lead = ["Sitar", "Flute", "Fiddle"], Chords = ["Soft pad"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Flamenco", About = "Handclaps in twelve and fiery runs", World = true, Scales = [10, 19], Progressions = [[3, 2, 1, 0], [0, 1, 0, 1], [0, 1, 2, 1]], Bpm = 116, Pace = 0.8f, Notes = 0.5f, Steps = 12, Beats = 3, Grid = 1, Fills = false,
            Strum = [0, 3, 6, 8, 10], Pulse = [0, 6], Run = true, Phrases = [24, 48], Lengths = [3, 4, 6], Fill = 0.45f, Core = [Lead, Chords, Drums], Decay = 0.35f,
            Beat = [(C, "x..x..x.x.x."), (R, ".o..o..o.o.o"), (L, "x.....x.....")],
            Bass = ["Upright bass"], Lead = ["Plucked string", "Clean guitar"], Chords = ["Clean guitar", "Plucked string"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Arabic", About = "Maqam melodies over a darbuka", World = true, Scales = [19, 23, 22, 21], Progressions = [[0]], Bpm = 104, Pace = 0.2f, Notes = 0.45f, Voicing = None, Drones = 0.5f, Wet = 0.6f, Fills = false,
            Run = true, Phrases = [32, 64], Lengths = [4, 6, 8, 12], Slides = 0.3f, Fill = 0.5f, Core = [Lead, Drums, Bass], Pulse = [0, 6, 8], Walk = [0, 0, 0],
            Beat = [(L, "x......xx......."), (R, "..x..x....x.x.xx"), (U, "..x...x.....x...")],
            Bass = ["Upright bass", "Picked"], Lead = ["Plucked string", "Reed", "Fiddle"], Chords = ["Strings"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Klezmer", About = "Laughing and crying at a wedding", World = true, Scales = [19, 21, 8], Progressions = [[0, 0, 3, 0], [0, 6, 0, 6], [0, 3, 6, 0]], Bpm = 126, Pace = 0.6f, Notes = 0.5f,
            Strum = [2, 6, 10, 14], Pulse = [0, 4, 8, 12], Walk = [0, 4], Run = true, Lengths = [6, 8, 12], Slides = 0.3f, Fill = 0.65f, Core = [Lead, Bass, Drums], Decay = 0.3f,
            Beat = [(K, "x...x...x...x..."), (S, "..x...x...x...xo"), (X, "............o...")],
            Bass = ["Upright bass"], Lead = ["Reed", "Fiddle"], Chords = ["Accordion"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Bossa nova", About = "Soft and swaying, by the sea", World = true, Scales = [2, 4], Progressions = [[0, 5, 1, 4], [0, 1, 4, 0], [0, 3, 2, 5]], Bpm = 126, Pace = 0.7f, Notes = 0.35f, Drums = 1, Voicing = Seventh, Wet = 0.5f, Fills = false,
            Strum = [0, 6, 12], Pulse = [0, 6, 8, 14], Walk = [0, 4, 4, 0], Run = true, Lengths = [8, 12, 16], Fill = 0.35f, Beat = [(R, "x..x..x...x..x.."), (H, "x.x.x.x.x.x.x.x."), (K, "x.....xxx.....xx")],
            Bass = ["Upright bass"], Lead = ["Flute", "Clean guitar", "Whistle"], Chords = ["Clean guitar"], Kits = ["Acoustic", "Minimal"],
        },
        Base with
        {
            Name = "Salsa", About = "Clave, cowbell and a rolling montuno", World = true, Scales = [4, 3, 2], Progressions = [[0, 3, 4, 3], [0, 3], [1, 4, 0, 0]], Bpm = 184, Pace = 0.8f, Notes = 0.45f, Voicing = Triad,
            Strum = [0, 3, 6, 10, 12, 14], Pulse = [6, 12], Walk = [4, 0], Lengths = [4, 6, 8], Fill = 0.35f, Core = [Bass, Drums, Chords], Decay = 0.35f,
            Beat = [(R, "..x.x...x..x..x."), (B, "x...x.xxx...x.xx"), (U, "......xx......xx"), (H, "x.xxx.xxx.xxx.xx")],
            Bass = ["Upright bass", "Rubber"], Lead = ["Brass", "Flute"], Chords = ["Electric piano", "Organ"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Afrobeat", About = "Interlocking guitars and a groove that never stops", World = true, Scales = [4, 6], Progressions = [[0]], Bpm = 110, Pace = 0.2f, Notes = 0.4f, Voicing = None, Extra = [B, U, T],
            Strum = [0, 3, 4, 7, 10, 12, 14], Pulse = [0, 3, 6, 10, 12], Walk = [0, 0, 4, 6, 4], Lengths = [4, 6, 12], Fill = 0.25f, Core = [Bass, Drums, Chords], Decay = 0.3f,
            Beat = [(K, "x.....x...x....."), (S, "....x..o..o.x..."), (H, "x.xxx.xxx.xxx.xx"), (B, "x..x..x...x.x...")],
            Bass = ["Picked", "Rubber"], Lead = ["Brass", "Reed", "Organ"], Chords = ["Clean guitar"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Kora", About = "Rippling strings from West Africa", World = true, Scales = [2, 11], Progressions = [[0, 0, 3, 3], [0, 4, 3, 0]], Bpm = 108, Pace = 0.6f, Notes = 0.55f, Drums = 1, Voicing = None, Grid = 1, Wet = 0.7f, Fills = false,
            Strum = [0, 3, 6, 9, 12, 14], Pulse = [0, 6, 8, 14], Walk = [0, 4, 0, 4], Run = true, Phrases = [32, 24], Lengths = [4, 6], Fill = 0.65f, Core = [Lead, Chords, Bass],
            Beat = [(R, "x..x..x...x.x..."), (L, "x.......x.......")],
            Bass = ["Upright bass"], Lead = ["Plucked string"], Chords = ["Plucked string", "Clean guitar"], Kits = ["Acoustic", "Minimal"],
        },
        Base with
        {
            Name = "Ethio-jazz", About = "Smoky pentatonics from Addis Ababa", World = true, Scales = [32, 37, 36, 33], Progressions = [[0]], Bpm = 100, Pace = 0.2f, Notes = 0.4f, Steps = 12, Beats = 6, Voicing = None, Wet = 0.7f, Fills = false,
            Strum = [0, 4, 6, 10], Pulse = [0, 4, 6, 10], Walk = [0, 2, 0, 3], Run = true, Phrases = [24, 48], Lengths = [4, 6, 12], Slides = 0.2f, Fill = 0.45f,
            Beat = [(K, "x.....x..x.."), (S, "...x.....x.o"), (D, "x.xx.xx.xx.x")],
            Bass = ["Upright bass"], Lead = ["Reed", "Brass", "Organ"], Chords = ["Electric piano", "Organ"], Kits = ["Acoustic"],
        },
        Base with
        {
            Name = "Japanese", About = "Koto and flute with room to breathe", World = true, Scales = [32, 33, 35], Progressions = [[0]], Bpm = 72, Pace = 0.2f, Notes = 0.25f, Drums = 1, Voicing = None, Wet = 1f, Fills = false,
            Strum = [0, 6, 8], Pulse = [0], Phrases = [48, 64], Run = true, Lengths = [8, 12, 24], Slides = 0.15f, Fill = 0.25f, Core = [Lead, Chords],
            Beat = [(L, "x............o.."), (R, "........o.....o.")], Decay = 0.7f,
            Bass = ["Upright bass", "Sub bass"], Lead = ["Flute", "Plucked string"], Chords = ["Plucked string"], Kits = ["Cavern"], Drones = 0.2f,
        },
    ];

    /// <summary>Every genre in every mood.</summary>
    private static readonly Style[][] Mixed = [.. All.Select((g, i) => Mood.All.Select((m, j) => i == 0 ? m : j == 0 ? g : Blend(g, m)).ToArray())];
    /// <summary>What endless music goes by with this genre and mood. Without a genre that is the mood alone, and ambient.</summary>
    public static Style Of(int genre, int mood) => Mixed[genre][mood];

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
