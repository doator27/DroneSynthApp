namespace DroneSynth.Core;

/// <summary>The instruments that can be grouped, and the names of the groups. Every instrument is in one group.</summary>
public static class Mix
{
    public const int Groups = 6, Lines = Groove.RowCount, Drones = Lines + Groove.LineCount, Tracks = Drones + 2;
    public static readonly string[] GroupNames = ["Drones", "Drums", "Samples", "Synths", "Group 5", "Group 6"];
    public static string TrackName(int track) => track < Lines ? Groove.DrumNames[track] : track < Drones ? Groove.LineNames[track - Lines] : track == Drones ? "DRONE I" : "DRONE II";
    /// <summary>The instrument's own level.</summary>
    public static ParamId TrackLevel(int track) => track < Groove.DrumCount ? ParamId.DrumLevel1 + track : track < Lines ? ParamId.SampleLevel1 + track - Groove.DrumCount
        : track < Drones ? ParamId.LineLevel1 + (track - Lines) * Params.LineStride : track == Drones ? ParamId.Volume1 : ParamId.Volume2;
    internal static int DefaultGroup(int track) => track < Groove.DrumCount ? 1 : track < Lines ? 2 : track < Drones ? 3 : 0;
    public static int GroupOf(Patch p, int track) => (int)p[ParamId.TrackGroup1 + track];
    public static int Members(Patch p, int group) => Enumerable.Range(0, Tracks).Count(t => GroupOf(p, t) == group);

    /// <summary>A name that fits on the page, or null if nothing is left of it.</summary>
    public static string? CleanName(string? name)
    {
        var s = new string((name ?? "").Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).ToArray()).Trim();
        return s.Length == 0 ? null : s.Length > 14 ? s[..14].Trim() : s;
    }
}

/// <summary>Adds the instruments up in their groups and gives each group its level, place, filter, drive and pump. Runs on the audio thread.</summary>
internal sealed class GroupMixer(float sampleRate, TrackScopes scopes)
{
    private struct Bus
    {
        public float L, R, Echo, Room; // this sample's sums; Echo and Room are what the instruments send themselves
        public float Level, Pan, Filter, Drive, Pump, Spread, ToEcho, ToRoom, G;
        public float LevelGoal, PanGoal, FilterGoal, DriveGoal, PumpGoal, SpreadGoal, EchoGoal, RoomGoal;
        public StateFilter FilterL, FilterR, FilterEcho, FilterRoom;
        public bool Used;
    }

    private readonly Bus[] _bus = NewBuses();
    private readonly int[] _group = [.. Enumerable.Range(0, Mix.Tracks).Select(Mix.DefaultGroup)];
    private readonly float[] _place = new float[Mix.Tracks], _placeGoal = new float[Mix.Tracks]; // random pan, -1..+1
    private readonly float[] _peaks = new float[Mix.Groups];
    private Noise _random = new((uint)Environment.TickCount * 2654435761u | 1);
    private readonly float[] _heard = new float[Mix.Tracks]; // for the displays
    private int _count, _wander;
    private float _duck;
    private bool _side;

    private static Bus[] NewBuses()
    {
        var b = new Bus[Mix.Groups];
        for (int i = 0; i < b.Length; i++) b[i].Level = b[i].LevelGoal = 1f;
        return b;
    }

    /// <summary>The group's loudest moment since the last call.</summary>
    public float TakePeak(int group) { float p = _peaks[group]; _peaks[group] = 0f; return p; }

    /// <summary>Reads the controls. Called before each block of samples.</summary>
    public void Set(float[] p)
    {
        for (int g = 0; g < Mix.Groups; g++) _bus[g].Used = false;
        for (int t = 0; t < Mix.Tracks; t++) _bus[_group[t] = (int)p[(int)ParamId.TrackGroup1 + t]].Used = true;
        bool solo = false;
        for (int g = 0; g < Mix.Groups; g++) solo |= _bus[g].Used && p[(int)ParamId.GroupSolo1 + g] >= 0.5f; // an empty group can't silence the rest
        for (int g = 0; g < Mix.Groups; g++)
        {
            ref var b = ref _bus[g];
            float V(ParamId first) => p[(int)first + g];
            bool silent = V(ParamId.GroupMute1) >= 0.5f || (solo && V(ParamId.GroupSolo1) < 0.5f);
            b.LevelGoal = silent ? 0f : Params.GroupGain(V(ParamId.GroupLevel1));
            b.PanGoal = V(ParamId.GroupPan1) * 2f - 1f;
            b.FilterGoal = V(ParamId.GroupFilter1) * 2f - 1f;
            b.DriveGoal = V(ParamId.GroupDrive1);
            b.PumpGoal = V(ParamId.GroupPump1);
            b.SpreadGoal = V(ParamId.GroupSpread1);
            b.EchoGoal = V(ParamId.GroupEcho1);
            b.RoomGoal = V(ParamId.GroupReverb1);
        }
    }

    /// <summary>A new hit or note: random pan gives it a new place.</summary>
    public void Hit(int track) => _placeGoal[track] = _random.Next();

    /// <summary>Starts a sample.</summary>
    public void Begin(float kick)
    {
        _duck += (kick - _duck) * 0.01f; // a couple of milliseconds, so ducking doesn't click
        for (int g = 0; g < _bus.Length; g++) _bus[g].L = _bus[g].R = _bus[g].Echo = _bus[g].Room = 0f;
        if (--_wander <= 0) { _wander = (int)(sampleRate * 1.5f); _side = !_side; Hit(Mix.Drones + (_side ? 1 : 0)); } // drones have no hits: they wander
        if ((_count & 7) == 0)
            for (int t = 0; t < _place.Length; t++) _place[t] += (_placeGoal[t] - _place[t]) * (t >= Mix.Drones ? 0.00016f : 0.0773f);
    }

    /// <summary>Adds an instrument, with how much of it goes to the echo and reverb by its own controls.</summary>
    public void Add(int track, float left, float right, float echo = 0f, float room = 0f)
    {
        if (left == 0f && right == 0f) return;
        ref var b = ref _bus[_group[track]];
        if (track > 0) // the kick doesn't duck itself
        {
            float duck = 1f - b.Pump * _duck;
            left *= duck; right *= duck;
        }
        float mono = (left + right) * 0.5f;
        if (track < Mix.Drones) _heard[track] += mono * b.Level;
        float place = _place[track] * b.Spread;
        b.L += left * (1f - Fast.Max(0f, place));
        b.R += right * (1f + Fast.Min(0f, place));
        b.Echo += mono * echo;
        b.Room += mono * room;
    }

    /// <summary>What the displays get as a drone's own sound. The drones often share their effects, so it is taken before those.</summary>
    public void Show(int drone, float sound) => _heard[Mix.Drones + drone] += sound * _bus[_group[Mix.Drones + drone]].Level;

    /// <summary>The finished groups together, and what they send to the shared echo and reverb.</summary>
    public (float L, float R, float Echo, float Room) Finish()
    {
        float left = 0f, right = 0f, echo = 0f, room = 0f;
        for (int g = 0; g < _bus.Length; g++)
        {
            ref var b = ref _bus[g];
            if ((_count & 7) == 0)
            {
                const float ease = 0.0316f;
                b.Pan += (b.PanGoal - b.Pan) * ease;
                b.Filter += (b.FilterGoal - b.Filter) * ease;
                b.Drive += (b.DriveGoal - b.Drive) * ease;
                b.Pump += (b.PumpGoal - b.Pump) * ease;
                b.Spread += (b.SpreadGoal - b.Spread) * ease;
                b.ToEcho += (b.EchoGoal - b.ToEcho) * ease;
                b.ToRoom += (b.RoomGoal - b.ToRoom) * ease;
            }
            b.Level += (b.LevelGoal - b.Level) * 0.004f;
            if (!b.Used) continue;
            float l = b.L, r = b.R, e = b.Echo, m = b.Room;
            if (b.Drive > 0.001f)
            {
                float k = 1f + 11f * b.Drive * b.Drive, after = MathF.Pow(k, -0.3f), amount = Fast.Min(1f, b.Drive * 5f);
                l += (Fast.Tanh(l * k) * after - l) * amount;
                r += (Fast.Tanh(r * k) * after - r) * amount;
            }
            float far = Fast.Abs(b.Filter);
            if (far > 0.005f)
            {
                bool high = b.Filter > 0f;
                if ((_count & 7) == 0 || b.G == 0f) b.G = Fast.Tan(MathF.PI * Params.SweepHz(b.Filter) / sampleRate);
                float amount = Fast.Min(1f, (far - 0.005f) * 20f); // slides in, so passing the middle doesn't click
                l += (b.FilterL.Step(l + 1e-12f, b.G, 1f, high, false) - l) * amount;
                r += (b.FilterR.Step(r + 1e-12f, b.G, 1f, high, false) - r) * amount;
                e += (b.FilterEcho.Step(e + 1e-12f, b.G, 1f, high, false) - e) * amount;
                m += (b.FilterRoom.Step(m + 1e-12f, b.G, 1f, high, false) - m) * amount;
            }
            l *= b.Level; r *= b.Level;
            float mono = (l + r) * 0.5f;
            echo += e * b.Level + mono * b.ToEcho;
            room += m * b.Level + mono * b.ToRoom;
            l *= 1f - Fast.Max(0f, b.Pan);
            r *= 1f + Fast.Min(0f, b.Pan);
            left += l; right += r;
            float peak = Fast.Max(Fast.Abs(l), Fast.Abs(r));
            if (peak > _peaks[g]) _peaks[g] = peak;
        }
        if (++_count % TrackScopes.Thinning == 0) scopes.Write(_heard);
        return (left, right, echo, room);
    }

    public void Reset()
    {
        for (int g = 0; g < _bus.Length; g++) { ref var b = ref _bus[g]; b.FilterL.Reset(); b.FilterR.Reset(); b.FilterEcho.Reset(); b.FilterRoom.Reset(); }
        Array.Clear(_peaks);
        Array.Clear(_heard);
    }
}
