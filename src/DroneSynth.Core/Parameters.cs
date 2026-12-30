namespace DroneSynth.Core;

/// <summary>Every control on the panel. Names are the keys used in preset files, so don't rename them.</summary>
public enum ParamId
{
    LfoWave1, LfoWave2, LfoRate, DestOsc1, DestOsc2, DestFilter1, DestFilter2,

    XWave1, OscMix1, OscDepth1, SubOct1, OscDest1, Pitch1, Reso1, Mode1, CutDepth1, Cutoff1, Volume1,
    XWave2, OscMix2, OscDepth2, SubOct2, OscDest2, Pitch2, Reso2, Mode2, CutDepth2, Cutoff2, Volume2,
    HardSync, PitchLink,

    AuxLevel, DelayMix, ReverbMix, PhonesVolume, MainOut,
    DelayTime, DelayDepth, DelayRepeats, DelayWave,
    ReverbAlgo, ReverbStereo,

    // Software extras (not on the hardware)
    Evolve, EvolveSpeed, Glide, KeyTarget, Analog,
    Scale, ScaleRoot,
    SeqOn, SeqRate, SeqSteps, Step1, Step2, Step3, Step4, Step5, Step6, Step7, Step8,
    MorphTime, Sleep,

    // Groove section: clock, drum machine and synth lines
    Play, Pattern, Chain, DroneSync, Tempo, Swing, GrooveLength, Pump, DrumLevel, DrumReverb, EchoTime, EchoRepeats,
    DrumOn1, DrumOn2, DrumOn3, DrumOn4, DrumOn5, DrumOn6, DrumOn7, DrumOn8, DrumOn9, DrumOn10, DrumOn11, DrumOn12, DrumOn13,
    DrumLevel1, DrumLevel2, DrumLevel3, DrumLevel4, DrumLevel5, DrumLevel6, DrumLevel7, DrumLevel8, DrumLevel9, DrumLevel10, DrumLevel11, DrumLevel12, DrumLevel13,
    DrumTune1, DrumTune2, DrumTune3, DrumTune4, DrumTune5, DrumTune6, DrumTune7, DrumTune8, DrumTune9, DrumTune10, DrumTune11, DrumTune12, DrumTune13,
    DrumDecay1, DrumDecay2, DrumDecay3, DrumDecay4, DrumDecay5, DrumDecay6, DrumDecay7, DrumDecay8, DrumDecay9, DrumDecay10, DrumDecay11, DrumDecay12, DrumDecay13,
    LineOn1, LineWave1, LineCutoff1, LineReso1, LineEnv1, LineAttack1, LineDecay1, LineChord1, LineEcho1, LineReverb1, LineLevel1,
    LineOn2, LineWave2, LineCutoff2, LineReso2, LineEnv2, LineAttack2, LineDecay2, LineChord2, LineEcho2, LineReverb2, LineLevel2,
    LineOn3, LineWave3, LineCutoff3, LineReso3, LineEnv3, LineAttack3, LineDecay3, LineChord3, LineEcho3, LineReverb3, LineLevel3,

    // Studio: sampler, live playing, arpeggiator and song
    SampleOn1, SampleOn2, SampleOn3, SampleOn4,
    SampleLevel1, SampleLevel2, SampleLevel3, SampleLevel4,
    SampleTune1, SampleTune2, SampleTune3, SampleTune4,
    SampleDecay1, SampleDecay2, SampleDecay3, SampleDecay4,
    ArpMode, ArpLine, ArpRate, ArpOctaves, ArpGate, LiveRecord, Hold, SongEnd,

    // Mixer: which group each instrument is in, and each group's controls
    TrackGroup1, TrackGroup2, TrackGroup3, TrackGroup4, TrackGroup5, TrackGroup6, TrackGroup7, TrackGroup8,
    TrackGroupLowTom, TrackGroupHighTom, TrackGroupCrash, TrackGroupRide, TrackGroupPedal, // added later: the numbered ones keep the instruments old presets gave them
    TrackGroup9,
    TrackGroup10, TrackGroup11, TrackGroup12, TrackGroup13, TrackGroup14, TrackGroup15, TrackGroup16, TrackGroup17,
    GroupLevel1, GroupLevel2, GroupLevel3, GroupLevel4, GroupLevel5, GroupLevel6,
    GroupPan1, GroupPan2, GroupPan3, GroupPan4, GroupPan5, GroupPan6,
    GroupSpread1, GroupSpread2, GroupSpread3, GroupSpread4, GroupSpread5, GroupSpread6,
    GroupFilter1, GroupFilter2, GroupFilter3, GroupFilter4, GroupFilter5, GroupFilter6,
    GroupDrive1, GroupDrive2, GroupDrive3, GroupDrive4, GroupDrive5, GroupDrive6,
    GroupPump1, GroupPump2, GroupPump3, GroupPump4, GroupPump5, GroupPump6,
    GroupEcho1, GroupEcho2, GroupEcho3, GroupEcho4, GroupEcho5, GroupEcho6,
    GroupReverb1, GroupReverb2, GroupReverb3, GroupReverb4, GroupReverb5, GroupReverb6,
    GroupMute1, GroupMute2, GroupMute3, GroupMute4, GroupMute5, GroupMute6,
    GroupSolo1, GroupSolo2, GroupSolo3, GroupSolo4, GroupSolo5, GroupSolo6,
    KeyLock, NoteGrid,
    LfoSync, LfoRate2,
    DrumSound1, DrumSound2, DrumSound3, DrumSound4, DrumSound5, DrumSound6, DrumSound7, DrumSound8, DrumSound9, DrumSound10, DrumSound11, DrumSound12, DrumSound13,
    Endless, EndlessPace, EndlessBusy, EndlessDrums, EndlessKey, EndlessSounds,
    EndlessMood, EndlessGenre,
    WaveShape1, WaveShape2, WaveShape3, WaveShape4, WaveShape5, WaveShape6, WaveShape7, // both drones, the three lines, both LFOs
    LfoRatio,
    DroneOn1, DroneOn2,
    EndlessStyle,
    LeadPoly,
}

public enum ParamKind { Knob, Bipolar, Selector }

/// <summary>Description of one control. Knob values are 0..1 (knob travel); selector values are the option index.</summary>
public sealed record ParamInfo(ParamId Id, string Name, ParamKind Kind, float Default, string[]? Options,
    Func<float, string> Format, string Help)
{
    public int Steps => Options?.Length ?? 0;
    public float Max => Options is null ? 1f : Options.Length - 1;

    public float Clamp(float v)
    {
        if (!float.IsFinite(v)) return Default;
        v = Math.Clamp(v, 0f, Max);
        return Options is null ? v : MathF.Round(v);
    }
}

/// <summary>Knob ranges from the DS-2 technical specification, and the table of all controls.</summary>
public static class Params
{
    public const float PitchMin = 27f, PitchMax = 1600f;
    public const float CutoffMin = 15f, CutoffMax = 12000f;
    public const float RateMin = 0.02f, RateMax = 70f;
    public const float DelayMin = 0.070f, DelayMax = 0.450f;

    /// <summary>Controls before this one belong to the drones and are smoothed for every sample.</summary>
    public const int DroneCount = (int)ParamId.Play;
    /// <summary>Distance between the same control on two synth lines.</summary>
    public const int LineStride = ParamId.LineOn2 - ParamId.LineOn1;

    public static readonly int Count = Enum.GetValues<ParamId>().Length;

    /// <summary>Exponential knob taper. The panel's centre marks (200 Hz pitch, 1 Hz rate) match this curve.</summary>
    public static float Exp(float x, float min, float max) => min * MathF.Pow(max / min, x);
    public static float ExpInverse(float value, float min, float max) => MathF.Log(value / min) / MathF.Log(max / min);
    public static float PitchHz(float x) => Exp(x, PitchMin, PitchMax);
    public static float CutoffHz(float x) => Exp(x, CutoffMin, CutoffMax);
    public static float RateHz(float x) => Exp(x, RateMin, RateMax);
    /// <summary>LFO II's speed as a multiple of LFO I's.</summary>
    public const float RatioMin = 1f / 16f, RatioMax = 16f;
    public static float Ratio(float x) => Exp(x, RatioMin, RatioMax);
    public static float RatioKnob(float ratio) => ExpInverse(ratio, RatioMin, RatioMax);

    /// <summary>Reads a ratio as people write it: 1.5, 1,5, 3/2 or 3:2, with or without an x.</summary>
    public static bool TryRatio(string text, out float ratio)
    {
        ratio = 0f;
        var parts = text.Trim().TrimEnd('x', 'X', '×').Replace(',', '.').Split('/', ':');
        if (parts.Length > 2) return false;
        var n = new float[] { 1f, 1f };
        for (int i = 0; i < parts.Length; i++)
            if (!float.TryParse(parts[i].Trim(), System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out n[i]) || !(n[i] > 0f)) return false;
        ratio = n[0] / n[1];
        return ratio is >= RatioMin and <= RatioMax;
    }

    public static float DelaySeconds(float x) => DelayMin + (DelayMax - DelayMin) * x;
    /// <summary>Attenuverter: 0..1 travel to -1..+1, squared so that small depths are easy to dial in.</summary>
    public static float Bipolar(float x) { float b = x * 2f - 1f; return b * MathF.Abs(b); }

    private static readonly ParamInfo[] Table = Build();
    public static ParamInfo Get(ParamId id) => Table[(int)id];
    public static IReadOnlyList<ParamInfo> All => Table;

    public static float[] Defaults() => Table.Select(p => p.Default).ToArray();

    public static string Hz(float f) => f switch
    {
        >= 10000 => $"{f / 1000:0.0}k",
        >= 1000 => $"{f / 1000:0.00}k",
        >= 100 => $"{f:0}",
        >= 10 => $"{f:0.0}",
        >= 1 => $"{f:0.00}",
        _ => $"{f:0.000}",
    };

    private static string Pct(float v) => $"{v * 100:0}%";
    private static string Signed(float v)
    {
        int p = (int)MathF.Round((v * 2 - 1) * 100);
        return p > 0 ? $"+{p}" : p.ToString();
    }

    private static string XWaveText(float v)
    {
        if (v < 0.02f) return "SQR";
        if (v > 0.98f) return "SAW";
        if (MathF.Abs(v - 0.5f) < 0.02f) return "TRI";
        return v < 0.5f ? $"S{(1 - 2 * v) * 100:0}T" : $"T{(2 - 2 * v) * 100:0}S";
    }

    private static ParamInfo[] Build()
    {
        var list = new List<ParamInfo>();
        void Knob(ParamId id, string name, float def, Func<float, string> f, string help) =>
            list.Add(new(id, name, ParamKind.Knob, def, null, f, help));
        void Bi(ParamId id, string name, string help) =>
            list.Add(new(id, name, ParamKind.Bipolar, 0.5f, null, Signed, help));
        void Sel(ParamId id, string name, int def, string[] o, string help) =>
            list.Add(new(id, name, ParamKind.Selector, def, o, v => o[Math.Clamp((int)v, 0, o.Length - 1)], help));

        string[] waves = ["I", "II"];
        Sel(ParamId.LfoWave1, "WAVE I", 1, LfoWaves.Names1, "LFO tap I waveform");
        Sel(ParamId.LfoWave2, "WAVE II", 1, LfoWaves.Names2, "LFO tap II waveform");
        Knob(ParamId.LfoRate, "RATE", 0.18f, v => Hz(RateHz(v)), "LFO base rate, 0.02 Hz to 70 Hz");
        Sel(ParamId.DestOsc1, "OSC I", 0, waves, "Which LFO wave modulates oscillator I");
        Sel(ParamId.DestOsc2, "OSC II", 1, waves, "Which LFO wave modulates oscillator II");
        Sel(ParamId.DestFilter1, "FILTER I", 0, waves, "Which LFO wave modulates filter I");
        Sel(ParamId.DestFilter2, "FILTER II", 1, waves, "Which LFO wave modulates filter II");

        for (int d = 1; d <= 2; d++)
        {
            ParamId P(ParamId first) => first + (d - 1) * (ParamId.XWave2 - ParamId.XWave1);
            Knob(P(ParamId.XWave1), "X-WAVE", 1f, XWaveText, "Crossfade square > triangle > sawtooth");
            Knob(P(ParamId.OscMix1), "OSC MIX", 0.25f, Pct, "Crossfade main oscillator > square sub oscillator");
            Bi(P(ParamId.OscDepth1), "LFO DEPTH", "LFO amount to pitch or x-wave (negative inverts)");
            Sel(P(ParamId.SubOct1), "SUB OSC", 0, ["-1", "-2"], "Sub oscillator one or two octaves down");
            Sel(P(ParamId.OscDest1), "LFO TO", 0, ["PITCH", "X-WAVE"], "What the oscillator LFO DEPTH knob modulates");
            Knob(P(ParamId.Pitch1), "PITCH", ExpInverse(d == 1 ? 55f : 55.3f, PitchMin, PitchMax),
                v => Hz(PitchHz(v)), "Oscillator pitch, 27 Hz to 1.6 kHz");
            Knob(P(ParamId.Reso1), "RESONANCE", 0.2f, Pct, "Filter resonance; self-oscillates near maximum");
            Sel(P(ParamId.Mode1), "FILTER", 0, ["LP", "HP"], "Low-pass or high-pass, 12 dB/oct");
            Bi(P(ParamId.CutDepth1), "LFO DEPTH", "LFO amount to filter cutoff (negative inverts)");
            Knob(P(ParamId.Cutoff1), "CUTOFF", 0.6f, v => Hz(CutoffHz(v)), "Filter cutoff, 15 Hz to 12 kHz");
            Knob(P(ParamId.Volume1), "VOL/DRIVE", 0.6f, v => v > 0.8f ? $"D{(v - 0.8f) * 500:0}" : Pct(v),
                "Drone level; past 80% it drives the amplifier into saturation");
        }
        Sel(ParamId.HardSync, "HARD SYNC", 0, ["OFF", "ON"], "Oscillator I restarts oscillator II's cycle");
        Sel(ParamId.PitchLink, "PITCH LINK", 0, ["OFF", "ON"], "PITCH II becomes an offset from PITCH I (centre = unison)");

        Knob(ParamId.AuxLevel, "AUX LEVEL", 0f, Pct, "Level of the signal at AUX IN");
        Knob(ParamId.DelayMix, "DELAY", 0.25f, Pct, "Delay dry/wet; 0 is a true bypass");
        Knob(ParamId.ReverbMix, "REVERB", 0.35f, Pct, "Reverb dry/wet; 0 is a true bypass");
        Knob(ParamId.PhonesVolume, "VOLUME", 0.6f, Pct, "What you hear; does not change recordings");
        Knob(ParamId.MainOut, "MAIN OUT", 0.7f, Pct, "Main level: heard, recorded and at the MAIN OUT jack");

        Knob(ParamId.DelayTime, "TIME", 0.8f, v => $"{DelaySeconds(v) * 1000:0}ms", "Delay time, 70 ms to 450 ms");
        Bi(ParamId.DelayDepth, "LFO DEPTH", "LFO amount to delay time (negative inverts)");
        Knob(ParamId.DelayRepeats, "REPEATS", 0.4f, Pct, "Delay repeats; self-oscillates near maximum");
        Sel(ParamId.DelayWave, "WAVE", 0, waves, "Which LFO wave modulates the delay time");
        Sel(ParamId.ReverbAlgo, "ALGORITHM", 5, Reverb.Names, "Reverb algorithm");
        Sel(ParamId.ReverbStereo, "REVERB", 0, ["STEREO", "MONO"], "Stereo or mono reverb");

        Knob(ParamId.Evolve, "EVOLVE", 0f, Pct, "Hands-off drift: how far controls wander from where you set them");
        Knob(ParamId.EvolveSpeed, "SPEED", 0.3f, v => $"{Evolver.Period(v):0}s", "How long one evolve movement takes");
        Knob(ParamId.Glide, "GLIDE", 0.3f, v => $"{GlideSeconds(v):0.00}s", "Slide time between played notes");
        Sel(ParamId.KeyTarget, "KEYS", 0, ["ALL", "I", "II", "BASS", "LEAD", "CHRD", "DRUM"], "What played notes control: both drones, one of them, a synth line, or the drums");
        Sel(ParamId.Analog, "SOUND", 1, ["CLEAN", "ANALOG"], "Clean digital, or drift, saturation and gritty delay");

        Sel(ParamId.Scale, "SCALE", 0, Scales.Names, "Scale lock: drones and notes snap to this scale");
        Sel(ParamId.ScaleRoot, "ROOT", 0, Scales.Roots, "The scale's home note");
        Sel(ParamId.SeqOn, "SEQ", 0, ["OFF", "ON"], "Step sequencer: moves the drones' pitch step by step");
        Knob(ParamId.SeqRate, "STEP TIME", 0.45f, v => SecondsText(StepSeconds(v)), "How long each step lasts, 0.1 s to 60 s");
        Sel(ParamId.SeqSteps, "STEPS", 3, ["1", "2", "3", "4", "5", "6", "7", "8"], "How many steps play before repeating");
        string[] semitones = Enumerable.Range(-12, 25).Select(n => n > 0 ? $"+{n}" : n.ToString()).ToArray();
        for (int i = 0; i < 8; i++)
            Sel(ParamId.Step1 + i, $"STEP {i + 1}", 12, semitones, "This step's pitch in semitones");
        Knob(ParamId.MorphTime, "MORPH", 0.5f, v => SecondsText(MorphSeconds(v)), "How long a morph to another preset takes, 2 s to 10 min");
        Sel(ParamId.Sleep, "SLEEP", 0, ["OFF", "15", "30", "60"], "Minutes until the sound fades out and mutes");

        Sel(ParamId.Play, "GROOVE", 0, ["STOP", "PLAY"], "Starts and stops the drums and synth lines; the drones carry on");
        Sel(ParamId.Pattern, "PATTERN", 0, ["A", "B", "C", "D"], "The pattern shown and played; a change is heard at the next bar");
        Sel(ParamId.Chain, "LOOP", 0, ["ONE", "A-B", "A-C", "A-D", "SONG"], "Repeat one pattern, play several in turn, or follow the song");
        Sel(ParamId.DroneSync, "DRONE SEQ", 0, ["FREE", "BEAT", "BAR", "2BAR"], "Moves the drones' step sequencer in time with the groove");
        Sel(ParamId.Tempo, "TEMPO", 90 - MinBpm, Enumerable.Range(MinBpm, 200 - MinBpm + 1).Select(n => n.ToString()).ToArray(), "Beats per minute");
        Knob(ParamId.Swing, "SWING", 0f, Pct, "Delays every second step for a looser feel");
        Sel(ParamId.GrooveLength, "LENGTH", 15, Enumerable.Range(1, 16).Select(n => n.ToString()).ToArray(), "Steps in a bar");
        Knob(ParamId.Pump, "PUMP", 0f, Pct, "How far each kick ducks the drones (works with the kick silenced too)");
        Knob(ParamId.DrumLevel, "DRUMS", 0.7f, Pct, "Level of the whole drum machine");
        Knob(ParamId.DrumReverb, "DRUM ROOM", 0.25f, Pct, "Reverb on the drums");
        Sel(ParamId.EchoTime, "ECHO TIME", 2, EchoNames, "Echo time of the synth lines in notes, following the tempo");
        Knob(ParamId.EchoRepeats, "ECHO REPEATS", 0.45f, Pct, "How long the synth lines' echo goes on");

        string[] onOff = ["ON", "OFF"];
        float[] drumDecay = [0.45f, 0.45f, 0.4f, 0.35f, 0.45f, 0.4f, 0.4f, 0.4f, 0.45f, 0.38f, 0.5f, 0.5f, 0.4f];
        for (int i = 0; i < Groove.DrumCount; i++) Sel(ParamId.DrumOn1 + i, Groove.DrumNames[i], 0, onOff, "Silences this drum");
        for (int i = 0; i < Groove.DrumCount; i++) Knob(ParamId.DrumLevel1 + i, Groove.DrumNames[i] + " LEVEL", i is 0 or 1 ? 0.75f : 0.6f, Pct, "How loud this drum is");
        for (int i = 0; i < Groove.DrumCount; i++) Knob(ParamId.DrumTune1 + i, Groove.DrumNames[i] + " TUNE", 0.4f, Pct, "This drum's pitch");
        for (int i = 0; i < Groove.DrumCount; i++) Knob(ParamId.DrumDecay1 + i, Groove.DrumNames[i] + " DECAY", drumDecay[i], Pct, "How long this drum rings");

        for (int l = 0; l < Groove.LineCount; l++)
        {
            ParamId P(ParamId first) => first + l * LineStride;
            T Pick<T>(T bass, T lead, T chords) => l == 0 ? bass : l == 1 ? lead : chords;
            Sel(P(ParamId.LineOn1), "LINE", 0, onOff, "Silences this line");
            Knob(P(ParamId.LineWave1), "WAVE", Pick(1f, 0f, 0.85f), XWaveText, "Crossfade square > triangle > sawtooth");
            Knob(P(ParamId.LineCutoff1), "CUTOFF", Pick(0.42f, 0.6f, 0.55f), v => Hz(CutoffHz(v)), "Filter cutoff before the envelope opens it");
            Knob(P(ParamId.LineReso1), "RESONANCE", Pick(0.55f, 0.3f, 0.2f), Pct, "Filter resonance");
            Knob(P(ParamId.LineEnv1), "ENVELOPE", Pick(0.5f, 0.35f, 0.3f), Pct, "How far each note opens the filter, up to 5 octaves");
            Knob(P(ParamId.LineAttack1), "ATTACK", Pick(0.05f, 0.05f, 0.3f), v => ShortTime(AttackSeconds(v)), "How slowly each note fades in");
            Knob(P(ParamId.LineDecay1), "DECAY", Pick(0.4f, 0.4f, 0.7f), v => ShortTime(DecaySeconds(v)), "How long each note takes to die away");
            Sel(P(ParamId.LineChord1), "CHORD", Pick(0, 0, 3), SynthLine.ChordNames, "Notes added above each step; scale lock keeps them in the scale");
            Knob(P(ParamId.LineEcho1), "ECHO", Pick(0f, 0.4f, 0.3f), Pct, "Amount sent to the echo");
            Knob(P(ParamId.LineReverb1), "REVERB", Pick(0f, 0.25f, 0.4f), Pct, "Amount sent to the reverb");
            Knob(P(ParamId.LineLevel1), "LEVEL", Pick(0.7f, 0.55f, 0.5f), Pct, "How loud this line is");
        }

        for (int i = 0; i < Groove.SampleCount; i++) Sel(ParamId.SampleOn1 + i, $"SAMPLE {i + 1}", 0, onOff, "Silences this sample");
        for (int i = 0; i < Groove.SampleCount; i++) Knob(ParamId.SampleLevel1 + i, $"SAMPLE {i + 1} LEVEL", 0.75f, Pct, "How loud this sample is");
        for (int i = 0; i < Groove.SampleCount; i++) Knob(ParamId.SampleTune1 + i, $"SAMPLE {i + 1} TUNE", 0.5f, v => SampleSemitones(v) is > 0 and var n ? $"+{n}" : SampleSemitones(v).ToString(), "Speed and pitch, -24 to +24 semitones");
        for (int i = 0; i < Groove.SampleCount; i++) Knob(ParamId.SampleDecay1 + i, $"SAMPLE {i + 1} DECAY", 1f, v => v >= 0.995f ? "FULL" : Pct(v), "How soon this sample fades; FULL plays it to the end");
        Sel(ParamId.ArpMode, "ARP", 0, Arpeggiator.Modes, "Arpeggiator: plays held keys, or the line's own steps, one note at a time");
        Sel(ParamId.ArpLine, "ARP LINE", 1, ["BASS", "LEAD", "CHRD"], "The synth line the arpeggiator plays");
        Sel(ParamId.ArpRate, "ARP RATE", 3, Arpeggiator.Rates, "Length of each arpeggio note");
        Sel(ParamId.ArpOctaves, "ARP OCTAVES", 1, ["1", "2", "3"], "How many octaves the arpeggio climbs");
        Knob(ParamId.ArpGate, "ARP GATE", 0.6f, Pct, "How much of each arpeggio note sounds");
        Sel(ParamId.LiveRecord, "REC", 0, ["OFF", "ON"], "Writes the notes and drums you play into the playing pattern");
        Sel(ParamId.Hold, "HOLD", 0, ["OFF", "ON"], "Keys stay down on a synth line; play one again to let it go");
        Sel(ParamId.SongEnd, "SONG END", 0, ["LOOP", "STOP"], "What happens after the last slot of the song");

        string[] groups = Enumerable.Range(1, Mix.Groups).Select(n => n.ToString()).ToArray();
        for (int t = 0; t < Mix.Tracks; t++) Sel(ParamId.TrackGroup1 + t, Mix.TrackName(t) + " GROUP", Mix.DefaultGroup(t), groups, "The mixer group this instrument is in");
        void Each(ParamId first, string name, Action<ParamId, string> add) { for (int g = 0; g < Mix.Groups; g++) add(first + g, $"GROUP {g + 1} {name}"); }
        void Middle(ParamId id, string name, Func<float, string> f, string help) => list.Add(new(id, name, ParamKind.Bipolar, 0.5f, null, f, help));
        Each(ParamId.GroupLevel1, "LEVEL", (id, n) => Knob(id, n, GroupUnity, v => v < 0.005f ? "OFF" : $"{20 * MathF.Log10(GroupGain(v)):+0.0;-0.0;0} dB", "How loud the whole group is; 0 dB leaves it as it is"));
        Each(ParamId.GroupPan1, "PAN", (id, n) => Middle(id, n, v => MathF.Round(v * 200 - 100) switch { < 0 and var l => $"L{-l:0}", > 0 and var r => $"R{r:0}", _ => "MID" }, "Moves the group left or right"));
        Each(ParamId.GroupSpread1, "RANDOM PAN", (id, n) => Knob(id, n, 0f, Pct, "Every hit or note lands somewhere new between left and right, this far out at most; drones wander slowly"));
        Each(ParamId.GroupFilter1, "FILTER", (id, n) => Middle(id, n, v => MathF.Abs(v - 0.5f) < 0.01f ? "OFF" : (v < 0.5f ? "under " : "over ") + Hz(SweepHz(v * 2 - 1)), "Left takes away the highs, right takes away the lows"));
        Each(ParamId.GroupDrive1, "DRIVE", (id, n) => Knob(id, n, 0f, Pct, "Adds grit and loudness"));
        Each(ParamId.GroupPump1, "PUMP", (id, n) => Knob(id, n, 0f, Pct, "How far each kick ducks the group (the kick itself is never ducked)"));
        Each(ParamId.GroupEcho1, "DELAY", (id, n) => Knob(id, n, 0f, Pct, "How much of the group goes to the shared delay, on top of what its instruments send"));
        Each(ParamId.GroupReverb1, "REVERB", (id, n) => Knob(id, n, 0f, Pct, "How much of the group goes to the shared reverb, on top of what its instruments send"));
        Each(ParamId.GroupMute1, "MUTE", (id, n) => Sel(id, n, 0, ["OFF", "ON"], "Silences the group"));
        Each(ParamId.GroupSolo1, "SOLO", (id, n) => Sel(id, n, 0, ["OFF", "ON"], "Only groups with solo on are heard"));
        Sel(ParamId.KeyLock, "STAY IN KEY", 0, onOff, "Keeps everything you play, write or make at random in the chosen key");
        Sel(ParamId.NoteGrid, "GRID", 0, ["1/16", "1/32", "1/64"], "The shortest step shown on the note pages and used when recording");
        Sel(ParamId.LfoSync, "LFO SYNC", 0, ["ON", "OFF", "RATIO"], "ON runs both LFOs together at RATE; OFF gives LFO II its own RATE II; RATIO runs it a number of times as fast as LFO I");
        Knob(ParamId.LfoRate2, "RATE II", 0.18f, v => Hz(RateHz(v)), "Speed of LFO II with SYNC off, 0.02 Hz to 70 Hz");
        for (int i = 0; i < Groove.DrumCount; i++) Sel(ParamId.DrumSound1 + i, Groove.DrumNames[i] + " SOUND", 0, DrumKit.Names, "Which kit this drum comes from");
        Sel(ParamId.Endless, "ENDLESS", 0, ["OFF", "ON"], "Music that makes itself up and never repeats, in the chosen key");
        Knob(ParamId.EndlessPace, "PACE", 0.35f, Pct, "How soon endless music moves on to other chords and sounds");
        Knob(ParamId.EndlessBusy, "NOTES", 0.3f, Pct, "How many notes endless music plays");
        Sel(ParamId.EndlessDrums, "ENDLESS DRUMS", 1, ["NONE", "SOFT", "BEAT"], "Drums in endless music");
        Sel(ParamId.EndlessKey, "ENDLESS KEY", 0, ["STAY", "WANDER"], "Whether endless music stays in the chosen key or moves to others over time");
        Sel(ParamId.EndlessSounds, "ENDLESS SOUNDS", 0, ["CHANGE", "KEEP"], "Whether endless music changes the instruments' sounds or keeps yours");
        Sel(ParamId.EndlessMood, "MOOD", 0, [.. Mood.All.Select(m => m.Name.ToUpperInvariant())], "The feeling endless music goes for. With no key chosen it also picks the scale");
        Sel(ParamId.EndlessGenre, "GENRE", 0, [.. Genre.All.Select(g => g.Name.ToUpperInvariant())], "The kind of music endless music plays. AMBIENT is slow and drifting");
        for (int i = 0; i < Waves.Parts.Length; i++) Sel(ParamId.WaveShape1 + i, Waves.Parts[i].ToUpperInvariant() + " SHAPE", 0, Waves.Names, "The wave it uses: its own, any built-in shape, or one you drew");
        Knob(ParamId.LfoRatio, "RATIO", RatioKnob(1.5f), v => $"{Ratio(v):0.###}x", "How many times as fast as LFO I LFO II runs, 1/16 to 16");
        Sel(ParamId.DroneOn1, "DRONE I", 0, onOff, "Silences this drone, whatever its volume");
        Sel(ParamId.DroneOn2, "DRONE II", 0, onOff, "Silences this drone, whatever its volume");
        Sel(ParamId.EndlessStyle, "GENRE STYLE", 0, [.. Enumerable.Range(0, GenreStyle.Most).Select(i => i == 0 ? "USUAL" : $"{i + 1}")], "Another way to play the genre endless music is in");
        Sel(ParamId.LeadPoly, "LEAD NOTES", 1, ["ONE", "MANY"], "MANY: lead notes ring over each other and several keys sound together. ONE: each note cuts off the last");

        for (int i = 0; i < list.Count; i++)
            if ((int)list[i].Id != i) throw new InvalidOperationException($"Parameter table out of order at {list[i].Id}");
        return list.ToArray();
    }

    public static int SampleSemitones(float v) => (int)MathF.Round((v - 0.5f) * 48f);
    /// <summary>The on/off control of a drum or sample row.</summary>
    public static ParamId RowOn(int row) => row < Groove.DrumCount ? ParamId.DrumOn1 + row : ParamId.SampleOn1 + row - Groove.DrumCount;
    private const float GroupUnity = 0.75f;
    /// <summary>A group fader's gain: 1 at three quarters, up to 1.8.</summary>
    public static float GroupGain(float v) => v / GroupUnity * (v / GroupUnity);
    /// <summary>Where the filter sweep cuts, from -1 (only the lowest lows left) through 0 (open) to +1 (only the highs left).</summary>
    public static float SweepHz(float x) => x < 0f ? Exp(-x, 18000f, 90f) : Exp(x, 20f, 7000f);
    private const int MinBpm = 40;
    public static float Bpm(float option) => MinBpm + option;
    public static float AttackSeconds(float x) => Exp(x, 0.002f, 2f);
    public static float DecaySeconds(float x) => Exp(x, 0.05f, 8f);
    private static string[] EchoNames => ["1/16", "1/8", "3/16", "1/4"];
    /// <summary>Echo time for a note length, halved until it fits the delay line.</summary>
    public static float EchoSeconds(int option, float bpm)
    {
        float s = 15f / bpm * (option switch { 0 => 1, 1 => 2, 2 => 3, _ => 4 });
        while (s > 0.9f) s /= 2f;
        return s;
    }
    private static string ShortTime(float s) => s < 0.9995f ? $"{s * 1000:0}ms" : $"{s:0.0}s";

    public static float GlideSeconds(float x) => 3f * x * x;
    public static float StepSeconds(float x) => Exp(x, 0.1f, 60f);
    public static float MorphSeconds(float x) => Exp(x, 2f, 600f);
    public static float SleepSeconds(float option) => (int)option switch { 1 => 900f, 2 => 1800f, 3 => 3600f, _ => 0f };

    private static string SecondsText(float s) => s < 10f ? $"{s:0.0}s" : s < 100f ? $"{s:0}s" : $"{s / 60:0.0}m";

    /// <summary>Settings about how you listen and play, left alone when another sound is loaded.</summary>
    public static readonly ParamId[] KeptOnLoad = [ParamId.PhonesVolume, ParamId.KeyTarget, ParamId.MorphTime, ParamId.Sleep, ParamId.LiveRecord, ParamId.Hold, ParamId.NoteGrid,
        ParamId.Endless, ParamId.EndlessPace, ParamId.EndlessBusy, ParamId.EndlessDrums, ParamId.EndlessKey, ParamId.EndlessSounds, ParamId.EndlessMood, ParamId.EndlessGenre, ParamId.EndlessStyle];
}
