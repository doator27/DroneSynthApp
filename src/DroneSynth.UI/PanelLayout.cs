using DroneSynth.Core;

namespace DroneSynth.UI;

/// <summary>Where everything sits, following the DS-2 front panel left to right.</summary>
public static class PanelLayout
{
    public const int Width = 128, Height = 48;
    public const int LfoX = 0, LfoW = 30, Drone1X = 30, Drone2X = 62, DroneW = 32, MixX = 94, MixW = 34;
    public const int Top = 1, PanelH = 26, ExtrasY = 27, ExtrasH = 6, VisualY = 33, VisualH = 13;
    public const int MeterY = 24;
    public const int Sections = 6;

    /// <summary>Commands behind the function key buttons, in F1..F12 order.</summary>
    public sealed record Commands((string Label, Action Run, Func<bool>? Active)[] Keys, Func<int> PianoBase);

    public static List<Widget> Build(Commands commands)
    {
        var w = new List<Widget>();

        // Section 0: Ultra LFO
        w.Add(new JackWidget(Jack.LfoRateIn, 2, 2, 0, "RATE"));
        w.Add(new JackWidget(Jack.LfoResetIn, 9, 2, 0, "RESET"));
        w.Add(new JackWidget(Jack.Wave1Out, 16, 2, 0, "WAV I"));
        w.Add(new JackWidget(Jack.Wave2Out, 23, 2, 0, "WAVII"));
        w.Add(new Knob(ParamId.LfoWave1, 4, 5, 0, "WAVE I"));
        w.Add(new Knob(ParamId.LfoWave2, 19, 5, 0, "WAVE II"));
        w.Add(new Knob(ParamId.LfoRate, 8, 11, 0, "RATE", large: true));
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

        // Section 5: software extras
        w.Add(new Knob(ParamId.Evolve, 2, 28, 5, "EVOLVE"));
        w.Add(new Knob(ParamId.EvolveSpeed, 11, 28, 5, "SPEED"));
        w.Add(new Knob(ParamId.Glide, 20, 28, 5, "GLIDE"));
        w.Add(new Switch(ParamId.Analog, 30, 28, 5, "SOUND", 6, 8));
        w.Add(new Switch(ParamId.KeyTarget, 30, 30, 5, "KEYS", 6, 5));
        for (int i = 0; i < commands.Keys.Length; i++)
        {
            var (label, run, active) = commands.Keys[i];
            w.Add(new Button(54 + i / 4 * 16, 28 + i % 4, 15, 5, $"F{i + 1}", label, run, active));
        }
        w.Add(new Piano(103, 28, 5, commands.PianoBase));
        return w;
    }
}
