namespace DroneSynth.Core;

/// <summary>Ways to play each genre, besides the usual one. Each changes what makes it different and keeps the rest.</summary>
public static class GenreStyle
{
    private const int K = Groove.Kick, S = Groove.Snare, C = Groove.Clap, H = Groove.Hat, O = Groove.OpenHat, R = Groove.Rim, B = Groove.Bell, L = Groove.LowTom, T = Groove.Tom, U = Groove.HighTom, D = Groove.Ride;
    private const string Backbeat = "....x.......x...", Four = "x...x...x...x...", Eighths = "x.x.x.x.x.x.x.x.", Offbeats = "..x...x...x...x.", Sixteenths = "xxxxxxxxxxxxxxxx";
    private static readonly int[] Seventh = [0, 2, 4, 6], Triad = [0, 2, 4], Fifth = [0, 4], Quarters = [0, 4, 8, 12], Eight = [0, 2, 4, 6, 8, 10, 12, 14];

    /// <summary>The most any genre has, with the usual one.</summary>
    public const int Most = 4;
    private sealed record Way(string Name, string About, Func<Style, Style> Change);

    // Settings keep a style's position in its genre's list, so only ever add to the end.
    private static readonly Dictionary<string, Way[]> Ways = new()
    {
        ["Ambient"] =
        [
            new("Deep space", "Low, dark and nearly still", s => s with { Higher = s.Higher - 7, Notes = 0.1f, Pace = 0.15f, Drums = 0, Wet = 1.3f, Bass = ["Sub bass", "Hollow choir"], Lead = ["Whistle", "Glass"], Chords = ["Hollow choir", "Soft pad"] }),
            new("Music box", "Small bells high up", s => s with { Higher = s.Higher + 5, Notes = 0.65f, Drums = 0, Lengths = [6, 8, 12], Lead = ["Bell", "Metal bars", "Glass"], Chords = ["Soft pad", "Bell"] }),
            new("Slow pulse", "A heartbeat underneath", s => s with { Pulse = [0, 6, 8], Drums = 1, Beat = [(K, "x.....x........."), (H, "....x.......x..."), (R, "..............o.")], Bass = ["Sub bass", "Rubber"], Kits = ["Minimal", "808"] }),
        ],
        // ---- Western
        ["Rock"] =
        [
            new("Ballad", "Slow, with room for the tune", s => s with { Bpm = 74, Voicing = Triad, Strum = [0, 6, 8, 14], Pulse = [0, 8, 14], Walk = [0, 0, 4], Wet = 0.7f, Decay = 0.75f, Lengths = [8, 12, 16], Beat = [(K, "x.........x....."), (S, Backbeat), (D, Eighths)], Chords = ["Clean guitar", "Electric piano"], Lead = ["Fuzz guitar", "Strings"] }),
            new("Hard rock", "Heavy riffs with gaps in them", s => s with { Bpm = 104, Scales = [6, 3, 4], Strum = [0, 3, 6, 8, 11, 14], Pulse = [0, 3, 6, 8, 11, 14], Walk = [0, 0, 0, 0, 0, 6], Beat = [(K, "x..x....x.x....."), (S, Backbeat), (O, Four)] }),
            new("Surf", "Twang, toms and salt water", s => s with { Bpm = 158, Scales = [8, 3, 19], Wet = 1f, Slides = 0.3f, Run = true, Fill = 0.55f, Beat = [(K, "x...x...x...x..."), (S, "....x.x.....x..."), (T, "x.x...x.x.x...x."), (D, Eighths)], Lead = ["Clean guitar"], Chords = ["Clean guitar", "Organ"] }),
        ],
        ["Blues"] =
        [
            new("Slow blues", "Late at night, in no hurry", s => s with { Bpm = 60, Swing = 0.6f, Wet = 0.6f, Fill = 0.45f, Lengths = [6, 8, 12, 16], Pulse = Quarters, Walk = [0, 2, 4, 5] }),
            new("Boogie", "A rolling left hand", s => s with { Bpm = 146, Walk = [0, 2, 4, 5, 6, 5, 4, 2], Strum = [0, 6, 8, 14], Beat = [(K, Four), (S, Backbeat), (D, "x.xxx.xxx.xxx.xx")], Lead = ["Electric piano", "Reed"], Chords = ["Electric piano"] }),
            new("Minor blues", "The sad kind", s => s with { Scales = [3], Bpm = 84, Pulse = Quarters, Walk = [0, 2, 4, 6], Voicing = Seventh, Strum = [0, 6] }),
        ],
        ["Jazz"] =
        [
            new("Ballad", "Slow and close", s => s with { Bpm = 64, Fill = 0.35f, Lengths = [8, 12, 16, 24], Wet = 0.7f, Strum = [0, 10], Beat = [(D, "x...x.x.x...x.x."), (H, Backbeat)] }),
            new("Bebop", "Very fast, very many notes", s => s with { Bpm = 200, Fill = 0.8f, Lengths = [4, 6], Strum = [6, 10], Lead = ["Reed", "Brass"] }),
            new("Modal", "One scale for a long time, then up a step", s => s with
            {
                Bpm = 138, Scales = [4], Strum = [6, 12],
                Form = [new("Theme", 8) { Chords = [0], Rest = "x." }, new("Theme", 8) { Chords = [0], Rest = "x." }, new("Up a step", 8, 'B') { Chords = [1], Rest = "x." }, new("Solo", 16, 'S') { Chords = [0], Fresh = true }, new("Solo up a step", 8, 'T') { Chords = [1], Fresh = true, Centre = 6 }, new("Theme", 8) { Chords = [0], Rest = "x." }],
            }),
        ],
        ["Country"] =
        [
            new("Train beat", "Brushes like wheels on a track", s => s with { Bpm = 132, Beat = [(K, "x.......x......."), (S, "xoxxxoxxxoxxxoxx")], Fill = 0.45f }),
            new("Waltz", "Three to a bar", s => s with { Bpm = 112, Steps = 12, Strum = [4, 8], Pulse = [0], Beat = [(K, "x..........."), (R, "....x...x...")], Fills = false }),
            new("Honky-tonk", "A shuffle in a noisy bar", s => s with { Bpm = 118, Swing = 0.5f, Pulse = Quarters, Walk = [0, 2, 4, 5], Lead = ["Electric piano", "Fiddle", "Clean guitar"], Beat = [(K, Four), (S, Backbeat), (H, "x.xxx.xxx.xxx.xx")] }),
        ],
        ["Funk"] =
        [
            new("Slap", "Busy bass with octaves", s => s with { Bpm = 112, Pulse = [0, 2, 3, 6, 8, 10, 11, 14], Walk = [0, 7, 0, 7, 0, 6, 7, 4], Strum = [4, 7, 12], Bass = ["Picked"] }),
            new("Slow jam", "Deep and greasy", s => s with { Bpm = 78, Swing = 0.25f, Strum = [0, 7, 10], Pulse = [0, 3, 10, 14], Walk = [0, 0, 6, 4], Wet = 0.6f, Decay = 0.6f, Lengths = [4, 6, 8, 12] }),
            new("New Orleans", "A street parade", s => s with { Bpm = 96, Swing = 0.4f, Scales = [12, 2], Beat = [(K, "x..x..x...x..x.."), (S, "x.xx.x.xx.xx.xox"), (B, "x...x...x...x...")], Pulse = [0, 3, 6, 12], Walk = [0, 2, 4, 5], Lead = ["Brass", "Reed"], Chords = ["Electric piano", "Brass"] }),
        ],
        ["Hip-hop"] =
        [
            new("Boom bap", "Hard kick, harder snare", s => s with { Bpm = 92, Beat = [(K, "x.x.......xx...."), (S, Backbeat), (H, Eighths)], Pulse = [0, 2, 10, 11], Walk = [0, 0, 4, 0], Kits = ["Lo-fi", "Acoustic"] }),
            new("Trap", "Half-time, rattling hats, huge bass", s => s with { Bpm = 142, Swing = 0f, Scales = [3, 10, 8], Beat = [(K, "x......x..x....."), (C, "........x......."), (H, "x.x.x.xxx.x.xxxx")], Pulse = [0, 7, 10], Bass = ["Sub bass"], Lead = ["Bell", "Flute", "Pluck"], Chords = ["Soft pad", "Strings"], Kits = ["808"] }),
            new("Jazzy", "Upright bass and warm keys", s => s with { Bpm = 88, Scales = [4], Progressions = [[1, 4, 0, 5], [0, 3]], Strum = [0, 10], Pulse = [0, 4, 8, 12], Walk = [0, 2, 4, 6], Bass = ["Upright bass"], Lead = ["Reed", "Electric piano", "Flute"] }),
        ],
        ["Classical"] =
        [
            new("March", "Four square, with a drum", s => s with { Bpm = 112, Drums = 1, Steps = 16, Strum = [4, 12], Pulse = [0, 8], Walk = [0, 4], Beat = [(K, "x.......x......."), (S, "x..xx.x.x..xxxxx")], Lead = ["Brass", "Flute"], Chords = ["Brass", "Strings"], Kits = ["Acoustic"] }),
            new("Adagio", "Slow strings that hold their breath", s => s with { Bpm = 58, Steps = 16, Strum = [], Pulse = [0], Attack = 0.6f, Decay = 0.95f, Wet = 1f, Fill = 0.3f, Lengths = [16, 24, 32], Beat = [(K, "x...............")], Lead = ["Strings", "Fiddle"], Bass = ["Strings"], Chords = ["Strings", "Hollow choir"] }),
            new("Baroque", "Running notes over a walking bass", s => s with { Bpm = 92, Steps = 16, Grid = 1, Fill = 0.85f, Lengths = [4], Strum = [0, 8], Pulse = [0, 2, 4, 6, 8, 10, 12, 14], Walk = [0, 1, 2, 1, 4, 3, 2, 1], Attack = 0.02f, Beat = [(K, "x.......x.......")], Lead = ["Plucked string", "Flute", "Fiddle"], Chords = ["Plucked string", "Organ"], Bass = ["Upright bass", "Strings"] }),
        ],
        ["House"] =
        [
            new("Deep", "Soft and late", s => s with { Bpm = 118, Swing = 0.2f, Wet = 0.8f, Strum = [0, 7], Decay = 0.8f, Pulse = [0, 3, 6, 11], Walk = [0, 0, 6, 4], Chords = ["Electric piano", "Soft pad"], Bass = ["Sub bass"] }),
            new("Acid", "A squelching line that never sits still", s => s with { Bpm = 126, Scales = [10, 6], Progressions = [[0]], Pulse = [0, 2, 3, 5, 6, 8, 10, 11, 13, 14], Walk = [0, 7, 0, 0, 1, 0, 7, 0, 6, 0], Bass = ["Acid"], Chords = ["Stab"] }),
            new("Piano house", "Big happy chords", s => s with { Bpm = 125, Scales = [2, 4], Voicing = Triad, Strum = [0, 3, 6, 8, 11, 14], Chords = ["Electric piano"], Lead = ["Saw lead", "Strings", "Electric piano"] }),
        ],
        ["Techno"] =
        [
            new("Dub techno", "Chords fading into fog", s => s with { Bpm = 122, Wet = 1.3f, Strum = [3], Decay = 0.7f, Pulse = [0, 6, 10], Voicing = Seventh, Beat = [(K, Four), (O, Offbeats), (R, ".......o......o.")], Chords = ["Stab", "Soft pad"], Bass = ["Sub bass"], Fill = 0.12f }),
            new("Hard", "Industrial and relentless", s => s with { Bpm = 150, Wet = 0.4f, Beat = [(K, Four), (O, Offbeats), (C, Backbeat), (H, Sixteenths), (T, "..x..x..x..x..x.")], Bass = ["Distorted bass", "Reese growl"], Kits = ["Industrial"] }),
            new("Minimal", "Hardly anything, placed just so", s => s with { Bpm = 126, Fill = 0.15f, Beat = [(K, Four), (H, "..x...x...x..xx."), (R, "...x......x.....")], Pulse = [3, 10], Strum = [11], Kits = ["Minimal"] }),
        ],
        ["Trance"] =
        [
            new("Psytrance", "A galloping bass and strange scales", s => s with { Bpm = 145, Scales = [10, 20, 19], Progressions = [[0]], Wet = 0.6f, Bass = ["Rubber", "Acid"], Lead = ["Acid", "Pluck"] }),
            new("Uplifting", "Arms in the air", s => s with { Bpm = 140, Scales = [3, 2], LeadHigher = 7, Fill = 0.95f, Wet = 1f, Chords = ["Strings", "Hollow choir"] }),
            new("Progressive", "Slower, longer, smoother", s => s with { Bpm = 126, Pulse = [2, 6, 10, 14], Fill = 0.5f, ChordEvery = 4, Lead = ["Pluck", "Glass"] }),
        ],
        ["Drum & bass"] =
        [
            new("Liquid", "Warm chords on top", s => s with { Bpm = 172, Scales = [4, 2], Progressions = [[0, 3], [1, 4, 0, 5]], Wet = 0.9f, Fill = 0.3f, Lead = ["Electric piano", "Flute", "Glass"], Chords = ["Electric piano", "Strings"], Bass = ["Sub bass"] }),
            new("Jungle", "Chopped breaks and reggae bass", s => s with { Bpm = 164, Beat = [(K, "x.x.......x..x.."), (S, "....x..x.x..x..x"), (D, Eighths)], Pulse = [0, 6, 8, 14], Walk = [0, 0, 4, 2], Bass = ["Sub bass"], Chords = ["Stab", "Organ"], Kits = ["Acoustic", "Lo-fi"] }),
            new("Neurofunk", "Twisted, dark bass", s => s with { Bpm = 176, Scales = [10, 13], Progressions = [[0]], Pulse = [0, 3, 6, 9, 11, 14], Walk = [0, 0, 1, 0, 6, 1], Wet = 0.4f, Bass = ["Reese growl", "Distorted bass"], Kits = ["909", "Industrial"] }),
        ],
        ["Gabber"] =
        [
            new("Early hardcore", "Slower and rougher, 1992", s => s with { Bpm = 160, Beat = [(K, Four), (O, Offbeats), (S, "....x..x.x..x...")], Kits = ["909", "Industrial"] }),
            new("Speedcore", "Twice the kicks", s => s with { Bpm = 200, Beat = [(K, Eighths), (O, Offbeats), (C, Backbeat)], Fill = 0.35f }),
            new("Happy hardcore", "Piano, smiles and a mad tempo", s => s with { Bpm = 170, Scales = [2], Progressions = [[0, 4, 5, 3], [0, 3, 4, 4]], Voicing = Triad, Strum = [0, 3, 6, 8, 11, 14], Lead = ["Saw lead", "Pluck"], Chords = ["Electric piano"], Bass = ["Rubber"], Kits = ["909"] }),
        ],
        ["Synthwave"] =
        [
            new("Outrun", "Foot down", s => s with { Bpm = 120, Pulse = [.. Enumerable.Range(0, 16)], Fill = 0.35f }),
            new("Dark", "The villain's theme", s => s with { Bpm = 108, Scales = [10, 8], Progressions = [[0, 1, 0, 5], [0, 5, 1, 0]], Voicing = Fifth, Bass = ["Distorted bass", "Reese growl"], Chords = ["Saw lead", "Brass"] }),
            new("Dreamwave", "Slow, hazy and nostalgic", s => s with { Bpm = 82, Scales = [2, 11], Wet = 1.1f, Pulse = [0, 6, 8, 14], Beat = [(K, "x.........x....."), (S, Backbeat), (H, Offbeats)], Lead = ["Bell", "Glass", "Whistle"], Chords = ["Soft pad", "Strings"] }),
        ],
        // ---- Around the world
        ["Reggae"] =
        [
            new("Steppers", "The kick on every beat", s => s with { Beat = [(K, Four), (R, "........x......."), (H, "x.x.x.x.x.x.x.x."), (O, "..............o.")], Pulse = [0, 3, 6, 8, 12], Walk = [0, 0, 2, 4, 2] }),
            new("Rocksteady", "Slower and sweeter", s => s with { Bpm = 128, Scales = [2], Progressions = [[0, 3, 4, 3], [0, 5, 3, 4]], Swing = 0.25f, Pulse = [0, 6, 8, 12, 14], Walk = [0, 2, 4, 5, 4] }),
            new("Lovers rock", "Smooth and romantic", s => s with { Bpm = 138, Scales = [2, 4], Voicing = Seventh, Fill = 0.28f, Lead = ["Flute", "Strings", "Electric piano"], Chords = ["Electric piano", "Organ"], Kits = ["Minimal", "808"] }),
        ],
        ["Dub"] =
        [
            new("Steppers dub", "Marching, with sirens", s => s with { Beat = [(K, Four), (R, "........x..o...."), (H, Offbeats)], Lead = ["Whistle", "Saw lead"] }),
            new("Deep dub", "Slower, lower, further away", s => s with { Bpm = 116, Pulse = [0, 8, 14], Walk = [0, 4, 2], Fill = 0.05f, Wet = 1.5f }),
            new("Melodica dub", "A thin tune over heavy bass", s => s with { Scales = [8, 3], Fill = 0.22f, Run = true, Lead = ["Accordion", "Reed"] }),
        ],
        ["Irish jig"] =
        [
            new("Slide", "Quicker and lighter", s => s with { Bpm = 196, Fill = 0.75f, Beat = [(L, "x.....x....."), (R, "....x.....x.")] }),
            new("Slow air", "One voice, no hurry, no drum", s => s with { Bpm = 66, Drums = 0, Fill = 0.4f, Lengths = [8, 12, 16, 24], Wet = 0.9f, Drones = 0.7f, Strum = [], Attack = 0.5f, Decay = 0.95f, Slides = 0.3f, Lead = ["Whistle", "Flute", "Fiddle"], Chords = ["Soft pad", "Strings"] }),
            new("Session", "Everyone in the pub joins in", s => s with { Bpm = 180, Drums = 2, Strum = [0, 4, 6, 10], Beat = [(L, "x..o..x..o.."), (R, "..xox...xox."), (K, "x.....x.....")], Chords = ["Accordion"] }),
        ],
        ["Irish reel"] =
        [
            new("Hornpipe", "Dotted and swaggering", s => s with { Bpm = 84, Swing = 0.6f, Fill = 0.85f }),
            new("Polka", "Short, bouncing and simple", s => s with { Bpm = 122, Grid = 2, Lengths = [6], Fill = 0.9f, Strum = [2, 6, 10, 14], Pulse = Quarters, Walk = [0, 4], Beat = [(L, Four), (R, Offbeats)] }),
            new("Slow reel", "The same notes with room to hear them", s => s with { Bpm = 74, Fill = 0.75f, Slides = 0.2f, Wet = 0.6f, Drones = 0.5f }),
        ],
        ["Gamelan"] =
        [
            new("Balinese", "Fast, bright and explosive", s => s with { Bpm = 138, Scales = [39], Drums = 2, LeadHigher = 8, Lead = ["Metal bars"], Chords = ["Metal bars", "Bell"] }),
            new("Javanese court", "Slow, soft and spacious", s => s with { Bpm = 56, Wet = 1.2f, Lead = ["Bell", "Flute"], Chords = ["Metal bars", "Glass"] }),
            new("Shadow play", "Only the bronze keys, no gongs", s => s with { Bpm = 104, Scales = [38], Drums = 0, Pulse = [0, 4, 8, 12], Bass = ["Metal bars"], Lead = ["Metal bars"], Chords = ["Metal bars"] }),
        ],
        ["Hindustani"] =
        [
            new("Morning raga", "Grave and quiet, before sunrise", s => s with { Bpm = 64, Scales = [20, 10, 26], Lengths = [12, 16, 24, 32], Lead = ["Flute", "Sitar"] }),
            new("Evening raga", "Bright and longing", s => s with { Bpm = 88, Scales = [11, 27] }),
            new("Fast teental", "Straight to the tabla", s => s with { Bpm = 148, Fill = 0.6f, Form = [new("Gat", 8) { Tihai = true }, new("Improvising", 8, 'Z') { Centre = 5, Full = 1.4f, Fresh = true, Tihai = true }, new("Gat", 8), new("Jhala", 8, 'J') { Centre = 7, Full = 2.2f, Fresh = true, Tihai = true }] }),
        ],
        ["Flamenco"] =
        [
            new("Soleá", "Slow and solemn", s => s with { Bpm = 72, Wet = 0.6f, Lengths = [4, 6, 8, 12], Fill = 0.35f }),
            new("Tangos", "Four beats, dug in deep", s => s with { Bpm = 112, Steps = 16, Beats = 4, Strum = [4, 6, 8, 12], Pulse = [0, 8], Beat = [(C, "....x...x...x..."), (R, "..o.o.o...o.o.oo"), (L, "x.......x.......")] }),
            new("Rumba", "Strummed and sunny", s => s with { Bpm = 108, Steps = 16, Beats = 4, Scales = [10, 3], Strum = [0, 3, 6, 8, 10, 12, 14], Pulse = [0, 6, 12], Beat = [(C, "x..x..x...x.x..."), (L, "x.....x.....x..."), (R, "..x.x...x.x...x.")] }),
        ],
        ["Arabic"] =
        [
            new("Saidi", "The stick dance of Upper Egypt", s => s with { Bpm = 112, Drums = 2, Beat = [(L, "x.....x.x......."), (R, "..x..x....x.x.xx")], Lead = ["Reed"] }),
            new("Ayyub", "Circling and hypnotic", s => s with { Bpm = 128, Drums = 2, Pulse = Quarters, Walk = [0, 0, 0, 0], Beat = [(L, Four), (R, "...x..x....x..x.")] }),
            new("Wahda", "One low beat and a long song", s => s with { Bpm = 72, Fill = 0.4f, Lengths = [6, 8, 12, 16], Pulse = [0], Walk = [0], Beat = [(L, "x..............."), (R, "......x...x.x...")], Lead = ["Fiddle", "Plucked string", "Flute"] }),
        ],
        ["Klezmer"] =
        [
            new("Hora", "A slow, limping three", s => s with { Bpm = 104, Steps = 12, Strum = [8], Pulse = [0], Walk = [0], Beat = [(K, "x..........."), (S, "........x...")], Fills = false }),
            new("Bulgar", "Three, three, two", s => s with { Bpm = 140, Strum = [0, 6, 12], Pulse = [0, 6, 12], Walk = [0, 4, 0], Beat = [(K, "x.....x.....x..."), (S, "..x.x...x.x...x.")] }),
            new("Doina", "A free lament, no beat at all", s => s with { Bpm = 60, Drums = 0, Strum = [], Pulse = [], Attack = 0.5f, Decay = 0.95f, Fill = 0.45f, Lengths = [4, 6, 12, 24], Slides = 0.5f, Wet = 0.8f, Form = [new("Lament", 8) { Fresh = true, Chords = [0] }, new("Rising", 8, 'B') { Fresh = true, Chords = [3, 3, 3, 0], Centre = 6 }] }),
        ],
        ["Bossa nova"] =
        [
            new("Slow samba", "Nearly a whisper", s => s with { Bpm = 92, Fill = 0.25f, Lengths = [12, 16, 24] }),
            new("Jazz samba", "Quicker, with solos", s => s with { Bpm = 168, Drums = 2, Fill = 0.5f, Lengths = [4, 6, 8], Lead = ["Reed", "Flute"], Form = [new("Theme", 8), new("Theme", 8), new("Solo", 16, 'S') { Fresh = true, Centre = 5 }, new("Theme", 8)] }),
            new("Just guitar", "One player and a tune", s => s with { Bpm = 116, Drums = 0, Strum = [0, 3, 6, 10, 12], Bass = ["Clean guitar"], Lead = ["Whistle", "Flute"] }),
        ],
        ["Salsa"] =
        [
            new("Son", "The older, sweeter root of it", s => s with { Bpm = 152, Lead = ["Plucked string", "Brass"], Chords = ["Plucked string", "Clean guitar"], Beat = [(R, "x..x..x...x.x..."), (U, "......xx......xx"), (H, "x.xxx.xxx.xxx.xx")] }),
            new("Cha-cha", "Slow, with one, two, cha-cha-cha", s => s with { Bpm = 124, Strum = [0, 4, 8, 12, 14], Beat = [(B, Four), (R, "..x.x...x..x..x."), (H, Eighths), (U, "............x.x.")] }),
            new("Mambo", "Big band, full speed", s => s with { Bpm = 196, Fill = 0.5f, Lead = ["Brass"], Chords = ["Electric piano", "Brass"] }),
        ],
        ["Afrobeat"] =
        [
            new("Slow burner", "It takes its time", s => s with { Bpm = 88, Pulse = [0, 3, 10], Walk = [0, 0, 6], Wet = 0.5f, Fill = 0.2f }),
            new("Horn battle", "Brass takes the lead", s => s with { Bpm = 118, Fill = 0.45f, Lead = ["Brass"], Form = [new("Horns", 8) { Rest = "x." }, new("Horns together", 8, 'B') { Full = 1.4f }, new("Solo", 8, 'S') { Fresh = true, Full = 1.6f }, new("Groove", 4, 'A', "l")] }),
            new("Afrobeats", "Today's Lagos, smooth and light", s => s with { Bpm = 104, Scales = [2, 3], Voicing = Triad, Progressions = [[0, 5, 3, 4], [5, 3, 0, 4]], Strum = [0, 6, 12], Pulse = [0, 6, 12], Walk = [0, 0, 4], Beat = [(K, "x.......x......."), (R, "x..x..x...x.x..."), (H, Offbeats), (S, "......x.....x...")], Bass = ["Sub bass"], Lead = ["Pluck", "Flute"], Chords = ["Electric piano", "Soft pad"], Kits = ["808"] }),
        ],
        ["Kora"] =
        [
            new("Lullaby", "Slow and gentle", s => s with { Bpm = 72, Fill = 0.4f, Drums = 0, Wet = 0.9f, Lengths = [6, 8, 12] }),
            new("Dance", "Calabash and quick strings", s => s with { Bpm = 128, Drums = 2, Beat = [(R, "x.xx.xx.x.xx.xx."), (L, "x.....x.x.....x.")] }),
            new("Two koras", "One keeps the pattern, one runs", s => s with { Strum = [0, 2, 3, 5, 6, 8, 10, 11, 13, 14], Form = [new("Together", 8), new("Runs", 8, 'B') { Falls = true, Fresh = true }] }),
        ],
        ["Ethio-jazz"] =
        [
            new("Tizita", "Memory and longing", s => s with { Bpm = 66, Scales = [32, 36], Wet = 0.9f, Fill = 0.35f, Lengths = [6, 12, 16], Slides = 0.35f }),
            new("Eskista", "The shoulder dance, fast", s => s with { Bpm = 140, Drums = 2, Beat = [(K, "x.....x....."), (S, "...x.x...x.x"), (H, "x.x.x.x.x.x.")] }),
            new("Addis funk", "In four, with a heavy groove", s => s with { Bpm = 104, Steps = 16, Beats = 4, Strum = [2, 6, 10, 14], Pulse = [0, 3, 6, 10], Beat = [(K, "x..x..x...x....."), (S, Backbeat), (H, Eighths)] }),
        ],
        ["Japanese"] =
        [
            new("Koto", "Plucked strings alone", s => s with { Drums = 0, Fill = 0.35f, Lead = ["Plucked string"], Lengths = [6, 8, 12] }),
            new("Taiko", "Big drums with a flute above", s => s with { Bpm = 112, Drums = 2, Strum = [0], Beat = [(L, "x..x..x.x..x..x."), (T, "....x.......x.xx"), (R, "x.x.x.x.x.x.x.x.")], Lead = ["Flute"] }),
            new("Festival", "Flutes and bells in the street", s => s with { Bpm = 118, Drums = 2, Scales = [35], Fill = 0.55f, Lengths = [4, 6, 8], Beat = [(L, "x...x...x...x..."), (B, "x.xxx.xxx.xxx.xx"), (T, "......x.......x.")], Lead = ["Flute", "Whistle"] }),
        ],
        // ---- Added later
        ["Metal"] = [new("Doom", "As slow and heavy as it gets", s => s with { Bpm = 60, Strum = [0, 8, 14], Pulse = [0, 8, 14], Wet = 0.6f, Decay = 0.95f, Fill = 0.15f, Beat = [(K, "x.......x.x....."), (S, Backbeat), (D, Four)] }), new("Thrash", "Flat out", s => s with { Bpm = 192, Strum = [.. Eight], Pulse = [.. Eight], Beat = [(K, "x.x.x.x.x.x.x.x."), (S, "..x...x...x...x."), (D, Four)] })],
        ["Punk"] = [new("Pop punk", "Fast, tuneful and heartbroken", s => s with { Bpm = 164, Progressions = [[0, 4, 5, 3], [5, 3, 0, 4]], Fill = 0.45f }), new("Post-punk", "Cold, with the bass out front", s => s with { Bpm = 142, Scales = [3], Wet = 0.8f, Strum = [2, 6, 10, 14], Walk = [0, 0, 2, 2, 4, 4, 2, 2], Chords = ["Clean guitar"], Lead = ["Clean guitar", "Square lead"], LeadHigher = 5 })],
        ["Soul"] = [new("Motown", "Tambourine on every beat", s => s with { Bpm = 120, Swing = 0f, Strum = Quarters, Beat = [(K, "x..x....x..x...."), (S, Four), (H, Eighths)] }), new("Neo-soul", "Lazy drums and rich chords", s => s with { Bpm = 76, Swing = 0.4f, Scales = [4], Voicing = [2, 4, 6, 8], Strum = [0, 7], Wet = 0.6f, Beat = [(K, "x......x..x....."), (R, Backbeat), (H, Eighths)], Kits = ["Lo-fi"], Chords = ["Electric piano"] })],
        ["Disco"] = [new("Italo", "Synths and neon", s => s with { Bpm = 124, Bass = ["Rubber", "Acid"], Lead = ["Square lead", "Saw lead"], Chords = ["Brass", "Strings"], Kits = ["808", "Classic"] }), new("Nu-disco", "Slower, filtered and smooth", s => s with { Bpm = 112, Pulse = [0, 3, 6, 8, 11, 14], Walk = [0, 7, 6, 0, 7, 4], Voicing = Seventh, Chords = ["Clean guitar", "Electric piano"], Wet = 0.6f })],
        ["Gospel"] = [new("Shout", "Double time, everyone on their feet", s => s with { Bpm = 160, Steps = 16, Beats = 4, Strum = [2, 6, 10, 14], Pulse = [.. Eight], Walk = [0, 2, 4, 5, 6, 5, 4, 2], Beat = [(K, Four), (S, Offbeats), (C, Backbeat)] }), new("Hymn", "Held chords, no drums", s => s with { Bpm = 72, Steps = 16, Beats = 4, Drums = 0, Strum = [0, 8], Pulse = [0, 8], Walk = [0, 0], Decay = 0.95f, Wet = 0.9f, Beat = [(K, "x...............")], Chords = ["Organ", "Hollow choir"], Lead = ["Hollow choir", "Organ"] })],
        ["Bluegrass"] = [new("Breakdown", "As fast as fingers go", s => s with { Bpm = 176, Fill = 0.95f, Lead = ["Plucked string"] }), new("Mountain ballad", "High, lonesome and slow", s => s with { Bpm = 84, Fill = 0.35f, Lengths = [8, 12, 16], Slides = 0.4f, Lead = ["Fiddle"], Wet = 0.6f })],
        ["Ska"] = [new("Two-tone", "Sharper and more nervous", s => s with { Bpm = 162, Scales = [3, 4], Lead = ["Organ", "Reed"] }), new("Early ska", "Jazzy, from Kingston in the sixties", s => s with { Bpm = 124, Swing = 0.35f, Scales = [2, 12], Lead = ["Brass", "Reed"], Chords = ["Electric piano", "Clean guitar"] })],
        ["Ragtime"] = [new("Slow drag", "For dancing close", s => s with { Bpm = 72, Swing = 0.3f }), new("Stride", "The left hand leaps", s => s with { Bpm = 124, Swing = 0.4f, Pulse = [0, 8], Walk = [0, 4], Voicing = Seventh, Fill = 0.75f })],
        ["Dubstep"] = [new("Deep", "Low and meditative", s => s with { Scales = [3, 10], Wet = 1f, Pulse = [0, 7, 11], Fill = 0.1f, Bass = ["Sub bass"], Chords = ["Soft pad", "Stab"], Kits = ["808", "Minimal"] }), new("Heavy", "Growling and rude", s => s with { Bpm = 146, Pulse = [0, 2, 3, 6, 8, 11, 12, 14], Walk = [0, 7, 0, 1, 0, 7, 6, 1], Bass = ["Distorted bass", "Reese growl"], Kits = ["Industrial"] })],
        ["Lo-fi"] = [new("Rainy day", "Even slower, almost no drums", s => s with { Bpm = 66, Drums = 1, Wet = 0.9f, Fill = 0.15f, Beat = [(K, "x..............."), (R, "........x......."), (H, "..o...o...o...o.")], Chords = ["Electric piano", "Soft pad"] }), new("Study beats", "Steady and unobtrusive", s => s with { Bpm = 84, Pulse = [0, 8, 10], Walk = [0, 0, 4], Fill = 0.25f, Lead = ["Clean guitar", "Bell", "Flute"] })],
        ["UK garage"] = [new("Four to the floor", "The older, straighter kind", s => s with { Bpm = 130, Beat = [(K, Four), (C, Backbeat), (O, Offbeats), (R, "...x..x....x..x.")], Chords = ["Organ"] }), new("Night bus", "Ghostly, hissing and lonely", s => s with { Bpm = 136, Wet = 1.2f, Scales = [3, 8], Fill = 0.12f, Attack = 0.4f, Decay = 0.9f, Strum = [], Lead = ["Whistle", "Glass"], Chords = ["Hollow choir", "Soft pad"], Kits = ["Lo-fi"] })],
        ["Minimalism"] = [new("Mallets", "Wooden and metal bars in patterns", s => s with { Bpm = 138, Lead = ["Metal bars", "Bell"], Chords = ["Metal bars", "Pluck"] }), new("Slow strings", "The same idea at half speed", s => s with { Bpm = 76, Grid = 2, Lengths = [8], Lead = ["Strings", "Fiddle"], Chords = ["Strings"], Wet = 1f })],
        ["Tango"] = [new("Milonga", "Quicker, with a skip in it", s => s with { Bpm = 104, Strum = [0, 3, 4, 6, 8, 11, 12, 14], Pulse = [0, 6, 8, 12], Walk = [0, 4, 4, 2], Beat = [(K, "x.....x.x...x...")] }), new("Nuevo", "Three, three, two and sharp edges", s => s with { Bpm = 124, Strum = [0, 6, 12], Pulse = [0, 6, 12], Walk = [0, 4, 0], Fill = 0.65f, Beat = [(K, "x.....x.....x..."), (R, "...o.....o....o.")] })],
        ["Samba"] = [new("Batucada", "Nothing but drums and a whistle", s => s with { Bpm = 112, Drums = 2, Lead = ["Whistle"], Fill = 0.1f, Form = [new("Drums", 8, 'A', "bcl"), new("Whistle", 4, 'A', "bc"), new("Everyone", 8)] }), new("Pagode", "Friends around a table", s => s with { Bpm = 86, Drums = 1, Lead = ["Plucked string", "Flute"], Fill = 0.4f })],
        ["Cumbia"] = [new("Digital", "Slower, with synths and echo", s => s with { Bpm = 86, Wet = 0.9f, Lead = ["Square lead", "Acid", "Whistle"], Chords = ["Stab", "Organ"], Bass = ["Sub bass"], Kits = ["808"] }), new("Coastal", "Flutes and hand drums", s => s with { Bpm = 104, Voicing = [], Lead = ["Flute"], Chords = ["Plucked string"], Beat = [(L, "x.......x......."), (U, "...x..x....x..x."), (H, "x.xxx.xxx.xxx.xx")] })],
        ["Reggaeton"] = [new("Old school", "Rough and direct", s => s with { Bpm = 100, Progressions = [[0]], Lead = ["Square lead", "Hoover"], Chords = ["Stab"] }), new("Slow and smooth", "For later in the evening", s => s with { Bpm = 84, Wet = 0.8f, Voicing = Seventh, Lead = ["Flute", "Glass"], Chords = ["Soft pad", "Electric piano"] })],
        ["Balkan"] = [new("Straight brass", "In two, at a gallop", s => s with { Bpm = 156, Steps = 16, Beats = 4, Strum = [2, 6, 10, 14], Pulse = [0, 4, 8, 12], Walk = [0, 4], Beat = [(K, Four), (S, "..x..xx...x..xx.")] }), new("Slow seven", "The same limp, heavy and sad", s => s with { Bpm = 88, Fill = 0.45f, Slides = 0.4f, Lengths = [4, 6, 10], Lead = ["Fiddle", "Reed"] })],
        ["Polka"] = [new("Oberkrainer", "Alpine and bright", s => s with { Bpm = 126, Lead = ["Reed", "Brass"], Chords = ["Clean guitar", "Accordion"] }), new("Ländler", "In three, for turning slowly", s => s with { Bpm = 126, Steps = 12, Strum = [4, 8], Pulse = [0], Beat = [(K, "x..........."), (H, "....x...x...")], Fills = false })],
        ["Persian"] = [new("Free singing", "Avaz, without a beat", s => s with { Bpm = 66, Drums = 0, Pulse = [], HeldBass = false, Drones = 0.9f, Lengths = [4, 6, 12, 24], Slides = 0.4f, Fill = 0.4f }), new("Reng", "The dance that ends the evening", s => s with { Bpm = 148, Drums = 2, Fill = 0.75f, Lengths = [6] })],
        ["Carnatic"] = [new("Slow kriti", "A song, given its full weight", s => s with { Bpm = 62, Lengths = [8, 12, 16], Slides = 0.6f, Lead = ["Fiddle", "Flute"] }), new("Tillana", "Quick syllables for a dancer", s => s with { Bpm = 126, Grid = 1, Fill = 0.6f, Lengths = [3, 4, 6] })],
        ["Bhangra"] = [new("Club", "With a big low kick", s => s with { Bpm = 98, Bass = ["Reese growl", "Sub bass"], Lead = ["Square lead", "Reed"], Beat = [(K, Four), (T, "...x..x....x..x."), (C, Backbeat), (H, Eighths)], Kits = ["808", "909"] }), new("Folk", "Dhol, voice and one string", s => s with { Bpm = 88, Lead = ["Reed", "Flute"], Wet = 0.3f })],
        ["Chinese"] = [new("Zither", "One player, many ripples", s => s with { Lead = ["Plucked string"], Bpm = 66, Fill = 0.45f }), new("Silk and bamboo", "A tea house band playing together", s => s with { Bpm = 104, Drums = 1, Fill = 0.65f, Lengths = [4, 6, 8], Lead = ["Flute", "Fiddle"], Chords = ["Plucked string"] })],
        ["Highlife"] = [new("Palm wine", "Slow guitars in the shade", s => s with { Bpm = 88, Swing = 0.25f, Drums = 1, Lead = ["Clean guitar"] }), new("Dance band", "Brass at the front", s => s with { Bpm = 132, Drums = 2, Lead = ["Brass", "Reed"], Chords = ["Clean guitar", "Electric piano"] })],
        ["Amapiano"] = [new("Private school", "Jazzy and soulful", s => s with { Scales = [4], Voicing = [2, 4, 6, 8], Lead = ["Reed", "Electric piano", "Flute"], Wet = 0.9f }), new("Log drum", "The bass does the talking", s => s with { Pulse = [0, 3, 5, 7, 10, 11, 14], Walk = [0, 7, 4, 0, 7, 6, 4], Fill = 0.12f, Form = [new("Shakers", 8, 'A', "bl"), new("Log drum", 16), new("Quiet", 4, 'A', "bk"), new("Log drum", 16)] })],
    };

    /// <summary>The names and descriptions of a genre's styles, the usual one first.</summary>
    public static readonly (string Name, string About)[][] Of = [.. Genre.All.Select(g => (((string, string)[])[("The usual", g.About), .. Ways[g.Name].Select(w => (w.Name, w.About))]))];

    /// <summary>A genre, or for ambient a mood, played in one of its styles.</summary>
    internal static Style Play(Style style, int genre, int way) => way > 0 && way < Of[genre].Length ? Ways[Genre.All[genre].Name][way - 1].Change(style) : style;
}
