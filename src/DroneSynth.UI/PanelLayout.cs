using DroneSynth.Core;

namespace DroneSynth.UI;

/// <summary>A command shown as a button. Key is its function key; Short is the label on touch screens (null = not shown).</summary>
public sealed record Command(string Key, string Label, string? Short, Action Run, Func<bool>? Active = null);

/// <summary>
/// Where everything sits, following the DS-2 front panel left to right. The full layout shows everything at once.
/// The compact one, for phones, puts the front panel on page 0 and the extras and displays on page 1. The groove section
/// follows on a page of its own, or on phones two: drums, then synth lines. The last page is the studio: sampler, song,
/// arpeggiator and a big keyboard.
/// </summary>
public sealed class PanelLayout(bool compact, bool touch)
{
    public const int Width = 128;
    public const int LfoX = 0, LfoW = 30, Drone1X = 30, Drone2X = 62, DroneW = 32, MixX = 94, MixW = 34;
    public const int Top = 1, PanelH = 26, StripH = 6;
    public const int MeterY = 24;
    public const int Sections = 15;
    public const int SamplerSection = 12, SongSection = 13, PlaySection = 14;
    public const int DrumSection = 8, LineSection = 9;

    public bool Compact { get; } = compact;
    public bool Touch { get; } = touch;
    public string[] PageNames => Compact ? ["DRONES", "EXTRAS", "DRUMS", "LINES", "STUDIO"] : ["DRONES", "GROOVE", "STUDIO"];
    public int Pages => PageNames.Length;
    public int GroovePage => Compact ? 2 : 1;
    public int LinesPage => Compact ? 3 : 1;
    public const int TransportY = 1, DrumsY = TransportY + StripH, LineH = 8;
    public int StudioPage => Pages - 1;
    public const int SamplerY = 1, SongH = 5, PianoH = 5;
    public int SamplerH => Groove.SampleCount * DrumRow + 2;
    public int SongY => SamplerY + SamplerH;
    public int PlayY => SongY + SongH;
    public int PianoY => PlayY + StripH;
    public int StudioEnd => PianoY + PianoH;
    private int DrumRow => Touch ? 2 : 1;
    public int DrumsH => Groove.DrumCount + 2;
    public int LinesY => Compact ? 1 : DrumsY + DrumsH;
    /// <summary>First free row under the synth lines.</summary>
    public int LinesEnd => LinesY + LineH * Groove.LineCount;
    public int Height => Compact ? 29 : 52;
    public int ExtrasPage => Compact ? 1 : 0;
    public int ExtrasY => Compact ? 1 : 27;
    public int MotionY => ExtrasY + StripH;
    public int VisualY => MotionY + StripH;
    public int StatusY => Height - 2;
    public int VisualH => StatusY - VisualY;
    /// <summary>First column of the touch buttons beside the status lines.</summary>
    public const int BarX = 71;

    public List<Widget> Build(IReadOnlyList<Command> commands, Func<int> pianoBase, IReadOnlyList<Command> tools, IReadOnlyList<Command> samplerTools)
    {
        var w = new List<Widget>();

        // Section 0: Ultra LFO
        w.Add(new JackWidget(Jack.LfoRateIn, 2, 2, 0, "RATE"));
        w.Add(new JackWidget(Jack.LfoResetIn, 9, 2, 0, "RESET"));
        w.Add(new JackWidget(Jack.Wave1Out, 16, 2, 0, "WAV I"));
        w.Add(new JackWidget(Jack.Wave2Out, 23, 2, 0, "WAVII"));
        w.Add(new Knob(ParamId.LfoWave1, 4, 5, 0, "WAVE I"));
        w.Add(new Knob(ParamId.LfoWave2, 19, 5, 0, "WAVE II"));
        w.Add(new Knob(ParamId.LfoRate, 2, 11, 0, "RATE", large: true));
        w.Add(new Knob(ParamId.LfoRate2, 19, 11, 0, "RATE II"));
        w.Add(new Switch(ParamId.LfoSync, 3, 17, 0, "LFO SYNC", 9, 5));
        w.Add(new Switch(ParamId.DestOsc1, 3, 18, 0, "OSC I", 14, 5));
        w.Add(new Switch(ParamId.DestOsc2, 3, 19, 0, "OSC II", 14, 5));
        w.Add(new Switch(ParamId.DestFilter1, 3, 20, 0, "FILTER I", 14, 5));
        w.Add(new Switch(ParamId.DestFilter2, 3, 21, 0, "FILTER II", 14, 5));

        // Sections 1 and 2: the drones
        for (int d = 0; d < 2; d++)
        {
            int x = d == 0 ? Drone1X : Drone2X, s = d + 1;
            ParamId P(ParamId first) => first + d * (ParamId.XWave2 - ParamId.XWave1);
            Jack J(Jack first) => first + d * (Jack.Pitch2In - Jack.Pitch1In);
            w.Add(new JackWidget(J(Jack.Pitch1In), x + 2, 2, s, "PITCH"));
            w.Add(new JackWidget(J(Jack.Pwm1In), x + 10, 2, s, "PWM"));
            w.Add(new JackWidget(J(Jack.Cutoff1In), x + 17, 2, s, "CUTOF"));
            w.Add(new JackWidget(J(Jack.Drone1Out), x + 25, 2, s, "OUT"));
            w.Add(new Knob(P(ParamId.XWave1), x + 2, 5, s, "X-WAVE"));
            w.Add(new Knob(P(ParamId.OscMix1), x + 12, 5, s, "OSCxSUB"));
            w.Add(new Knob(P(ParamId.OscDepth1), x + 22, 5, s, "LFO AMT"));
            w.Add(new Switch(P(ParamId.SubOct1), x + 2, 9, s, "SUB OCTAVE", 12, 8));
            w.Add(new Switch(P(ParamId.OscDest1), x + 2, 10, s, "LFO TO", 12, 8));
            w.Add(new Knob(P(ParamId.Pitch1), x + (d == 0 ? 9 : 2), 11, s, "PITCH", large: true));
            w.Add(new Knob(P(ParamId.Reso1), x + 2, 18, s, "RESO"));
            w.Add(new Switch(P(ParamId.Mode1), x + 12, 19, s, "", 0, 4));
            w.Add(new Knob(P(ParamId.CutDepth1), x + 22, 18, s, "LFO AMT"));
            w.Add(new Knob(P(ParamId.Cutoff1), x + 2, 22, s, "CUTOFF"));
            w.Add(new Knob(P(ParamId.Volume1), x + 22, 22, s, "VOL/DRV"));
        }
        w.Add(new Switch(ParamId.HardSync, Drone2X + 17, 13, 2, "SYNC", 5, 4));
        w.Add(new Switch(ParamId.PitchLink, Drone2X + 17, 15, 2, "LINK", 5, 4));

        // Section 3: mixer
        w.Add(new JackWidget(Jack.AuxIn, MixX + 3, 2, 3, "AUXIN"));
        w.Add(new JackWidget(Jack.MainOut, MixX + 14, 2, 3, "MAIN"));
        w.Add(new JackWidget(Jack.PhonesOut, MixX + 25, 2, 3, "PHONE"));
        w.Add(new Knob(ParamId.DelayMix, MixX + 2, 4, 3, "DELAY"));
        w.Add(new Knob(ParamId.ReverbMix, MixX + 13, 4, 3, "REVERB"));
        w.Add(new Knob(ParamId.MainOut, MixX + 24, 4, 3, "MAIN"));
        w.Add(new Knob(ParamId.AuxLevel, MixX + 2, 8, 3, "AUX LVL"));
        w.Add(new Knob(ParamId.PhonesVolume, MixX + 24, 8, 3, "VOLUME"));

        // Section 4: delay and reverb
        w.Add(new Knob(ParamId.DelayTime, MixX + 2, 13, 4, "TIME"));
        w.Add(new Knob(ParamId.DelayDepth, MixX + 13, 13, 4, "LFO AMT"));
        w.Add(new Knob(ParamId.DelayRepeats, MixX + 24, 13, 4, "REPEATS"));
        w.Add(new Switch(ParamId.DelayWave, MixX + 6, 17, 4, "LFO WAVE", 10, 6));
        w.Add(new RadioList(ParamId.ReverbAlgo, MixX + 2, 19, 4, 4, 10));
        w.Add(new Switch(ParamId.ReverbStereo, MixX + 6, 23, 4, "OUTPUT", 8, 8));

        int front = w.Count;

        // Section 5: software extras
        int y = ExtrasY + 1;
        w.Add(new Knob(ParamId.Evolve, 2, y, 5, "EVOLVE"));
        w.Add(new Knob(ParamId.EvolveSpeed, 11, y, 5, "SPEED"));
        w.Add(new Knob(ParamId.Glide, 20, y, 5, "GLIDE"));
        w.Add(new Switch(ParamId.Analog, 30, y, 5, "SOUND", 6, 8));
        w.Add(new Switch(ParamId.KeyTarget, 30, y + 1, 5, "KEY", 3, 3));
        w.Add(new Switch(ParamId.Sleep, 30, y + 3, 5, "SLEEP", 6, 4));
        if (Touch)
        {
            var shown = commands.Where(c => c.Short is not null).ToList();
            for (int i = 0; i < shown.Count; i++)
                w.Add(new Button(54 + i % 5 * 9, y + i / 5 * 2, 8, 2, 5, shown[i].Key, shown[i].Short!, shown[i].Run, shown[i].Active));
        }
        else
            for (int i = 0; i < commands.Count; i++)
                w.Add(new Button(54 + i / 4 * 16, y + i % 4, 15, 1, 5, commands[i].Key, commands[i].Label, commands[i].Run, commands[i].Active));
        w.Add(new Piano(103, y, 5, pianoBase));

        // Section 6: sequencer, scale, morph and the extra jacks
        y = MotionY + 1;
        for (int i = 0; i < 8; i++) w.Add(new Knob(ParamId.Step1 + i, 2 + i * 8, y, 6, $"STEP {i + 1}"));
        w.Add(new Knob(ParamId.SeqRate, 67, y, 6, "TIME"));
        w.Add(new Knob(ParamId.SeqSteps, 75, y, 6, "STEPS"));
        w.Add(new Knob(ParamId.ScaleRoot, 84, y, 6, "ROOT"));
        w.Add(new Knob(ParamId.Scale, 92, y, 6, "SCALE"));
        w.Add(new Knob(ParamId.MorphTime, 101, y, 6, "MORPH"));
        w.Add(new JackWidget(Jack.RandomOut, 111, y, 6, "RAND"));
        w.Add(new JackWidget(Jack.DriftOut, 119, y, 6, "DRIFT"));
        w.Add(new Switch(ParamId.SeqOn, 111, y + 3, 6, "SEQ", 4, 5));

        for (int i = front; i < w.Count; i++) w[i].Page = ExtrasPage;
        int groove = w.Count;

        // Section 7: clock, patterns and links to the drones
        y = TransportY + 1;
        w.Add(new Switch(ParamId.Play, 2, y, 7, "GROOVE", 8, 10));
        w.Add(new Switch(ParamId.Pattern, 2, y + 1, 7, "PATTERN", 8, 5));
        w.Add(new Switch(ParamId.Chain, 2, y + 2, 7, "LOOP", 8, 4));
        w.Add(new Switch(ParamId.DroneSync, 2, y + 3, 7, "DRN SEQ", 8, 5));
        w.Add(new Knob(ParamId.Tempo, 32, y, 7, "TEMPO"));
        w.Add(new Knob(ParamId.Swing, 40, y, 7, "SWING"));
        w.Add(new Knob(ParamId.GrooveLength, 48, y, 7, "LENGTH"));
        w.Add(new Knob(ParamId.Pump, 56, y, 7, "PUMP"));
        w.Add(new Knob(ParamId.DrumLevel, 64, y, 7, "DRUMS"));
        w.Add(new Knob(ParamId.DrumReverb, 72, y, 7, "ROOM"));
        w.Add(new Knob(ParamId.EchoTime, 80, y, 7, "ECHO"));
        w.Add(new Knob(ParamId.EchoRepeats, 88, y, 7, "REPEATS"));
        (int X, int Y, int W)[] spots = [(97, y, 11), (97, y + 2, 11), (109, y + 2, 5), (115, y + 2, 5), (121, y + 2, 5)];
        for (int i = 0; i < tools.Count; i++) w.Add(new Button(spots[i].X, spots[i].Y, spots[i].W, 2, 7, "", tools[i].Label, tools[i].Run));
        w.Add(new JackWidget(Jack.ClockOut, 109, y, 7, "CLOCK"));
        w.Add(new JackWidget(Jack.KickOut, 115, y, 7, "KICK"));
        w.Add(new JackWidget(Jack.BassOut, 121, y, 7, "BASS"));

        // Section 8: drum machine
        for (int d = 0; d < Groove.DrumCount; d++)
        {
            y = DrumsY + 1 + Array.IndexOf(Groove.RowOrder, d); // twelve rows only fit at one line each
            w.Add(new DrumLabel(d, 2, y, 1, DrumSection));
            for (int i = 0; i < Groove.Steps; i++) w.Add(new DrumCell(d, i, 10 + i * 4 + i / 4, y, 1, DrumSection));
            w.Add(new Slider(ParamId.DrumLevel1 + d, 78, y, 1, DrumSection, "LVL"));
            w.Add(new Slider(ParamId.DrumTune1 + d, 94, y, 1, DrumSection, "TUN"));
            w.Add(new Slider(ParamId.DrumDecay1 + d, 110, y, 1, DrumSection, "DEC"));
        }
        for (int i = groove; i < w.Count; i++) w[i].Page = GroovePage;
        int lines = w.Count;

        // Sections 9 to 11: synth lines
        (ParamId Id, string Label)[] knobs = [(ParamId.LineWave1, "WAVE"), (ParamId.LineCutoff1, "CUTOFF"), (ParamId.LineReso1, "RESO"),
            (ParamId.LineEnv1, "ENV"), (ParamId.LineAttack1, "ATTACK"), (ParamId.LineDecay1, "DECAY"), (ParamId.LineChord1, "CHORD"),
            (ParamId.LineEcho1, "ECHO"), (ParamId.LineReverb1, "REVERB"), (ParamId.LineLevel1, "LEVEL")];
        for (int l = 0; l < Groove.LineCount; l++)
        {
            y = LinesY + 1 + l * LineH;
            int s = LineSection + l, offset = l * Params.LineStride;
            for (int i = 0; i < knobs.Length; i++) w.Add(new Knob(knobs[i].Id + offset, 5 + i * 10, y, s, knobs[i].Label));
            w.Add(new Switch(ParamId.LineOn1 + offset, 108, y + 1, s, "LINE", 5, 5));
            for (int i = 0; i < Groove.Steps; i++) w.Add(new NoteCell(l, i, 5 + i * 7 + i / 4 * 2, y + 4, s));
        }
        for (int i = lines; i < w.Count; i++) w[i].Page = LinesPage;
        int studio = w.Count;

        // Section 12: sampler
        for (int r = 0; r < Groove.SampleCount; r++)
        {
            y = SamplerY + 1 + r * DrumRow;
            int row = Groove.DrumCount + r;
            w.Add(new DrumLabel(row, 2, y, DrumRow, SamplerSection));
            for (int i = 0; i < Groove.Steps; i++) w.Add(new DrumCell(row, i, 10 + i * 4 + i / 4, y, DrumRow, SamplerSection));
            w.Add(new Slider(ParamId.SampleLevel1 + r, 78, y, DrumRow, SamplerSection, "LVL"));
            w.Add(new Slider(ParamId.SampleTune1 + r, 94, y, DrumRow, SamplerSection, "TUN"));
            w.Add(new Slider(ParamId.SampleDecay1 + r, 110, y, DrumRow, SamplerSection, "DEC"));
        }

        // Section 13: song
        for (int i = 0; i < Groove.SongLength; i++) w.Add(new SongCell(i, 5 + i * 7 + i / 4 * 2, SongY + 1, SongSection));

        // Section 14: arpeggiator, live playing, sampler buttons. KEYS and LOOP are repeated here within easy reach.
        y = PlayY + 1;
        w.Add(new Switch(ParamId.KeyTarget, 2, y, PlaySection, "KEY", 3, 5));
        w.Add(new Switch(ParamId.LiveRecord, 2, y + 1, PlaySection, "REC", 5, 5));
        w.Add(new Switch(ParamId.Hold, 19, y + 1, PlaySection, "HOLD", 5, 5));
        w.Add(new Switch(ParamId.ArpMode, 2, y + 2, PlaySection, "ARP", 5, 6));
        w.Add(new Switch(ParamId.ArpLine, 2, y + 3, PlaySection, "PLAYS", 6, 6));
        w.Add(new Knob(ParamId.ArpRate, 40, y, PlaySection, "RATE"));
        w.Add(new Knob(ParamId.ArpOctaves, 48, y, PlaySection, "OCTAVES"));
        w.Add(new Knob(ParamId.ArpGate, 56, y, PlaySection, "GATE"));
        for (int i = 0; i < samplerTools.Count; i++) w.Add(new Button(65 + i % 2 * 10, y + i / 2 * 2, 9, 2, PlaySection, "", samplerTools[i].Label, samplerTools[i].Run));
        w.Add(new Switch(ParamId.Chain, 87, y, PlaySection, "LOOP", 9, 5));
        w.Add(new Switch(ParamId.SongEnd, 87, y + 1, PlaySection, "SONG END", 9, 5));
        w.Add(new Piano(4, PianoY + 1, PlaySection, pianoBase, 5));
        for (int i = studio; i < w.Count; i++) w[i].Page = StudioPage;
        return w;
    }
}
