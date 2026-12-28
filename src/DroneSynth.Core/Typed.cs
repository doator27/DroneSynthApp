using System.Globalization;

namespace DroneSynth.Core;

/// <summary>What a knob's value is called when it is typed: a number in a unit people know, or a ratio such as 3/2.</summary>
public sealed record Typed(string Unit, Func<float, float> To, bool Ratio = false)
{
    private static readonly Typed Percent = new("%", v => v * 100), Signed = new("-100 to 100", v => v * 200 - 100);
    private static readonly Typed Pitch = new("Hz", Params.PitchHz), Cutoff = new("Hz", Params.CutoffHz), Rate = new("Hz", Params.RateHz);

    /// <summary>How a knob is typed.</summary>
    public static Typed Of(ParamId id) => id switch
    {
        ParamId.Pitch1 or ParamId.Pitch2 => Pitch,
        ParamId.Cutoff1 or ParamId.Cutoff2 or ParamId.LineCutoff1 or ParamId.LineCutoff2 or ParamId.LineCutoff3 => Cutoff,
        ParamId.LfoRate or ParamId.LfoRate2 => Rate,
        ParamId.LfoRatio => new("times", Params.Ratio, true),
        ParamId.DelayTime => new("ms", v => Params.DelaySeconds(v) * 1000),
        ParamId.LineAttack1 or ParamId.LineAttack2 or ParamId.LineAttack3 => new("ms", v => Params.AttackSeconds(v) * 1000),
        ParamId.LineDecay1 or ParamId.LineDecay2 or ParamId.LineDecay3 => new("ms", v => Params.DecaySeconds(v) * 1000),
        ParamId.Glide => new("seconds", Params.GlideSeconds),
        ParamId.SeqRate => new("seconds", Params.StepSeconds),
        ParamId.MorphTime => new("seconds", Params.MorphSeconds),
        ParamId.EvolveSpeed => new("seconds", Evolver.Period),
        >= ParamId.SampleTune1 and <= ParamId.SampleTune4 => new("semitones", v => (v - 0.5f) * 48),
        >= ParamId.GroupLevel1 and <= ParamId.GroupLevel6 => new("dB", v => MathF.Max(-60, 20 * MathF.Log10(MathF.Max(Params.GroupGain(v), 1e-6f)))),
        _ => Params.Get(id).Kind == ParamKind.Bipolar ? Signed : Percent,
    };

    public static Typed Of(DroneControl c) => c switch
    {
        DroneControl.Pitch => Pitch,
        DroneControl.Cutoff => Cutoff,
        DroneControl.LfoRate => Rate,
        DroneControl.Ratio or DroneControl.LfoRatio => new("times", MoreDrone.Ratio, true),
        _ => c == DroneControl.Pan || MoreDrone.Info(c).Bipolar ? Signed : Percent,
    };

    /// <summary>A knob position as the number to type.</summary>
    public string Text(float knob)
    {
        float n = To(knob);
        return n.ToString(MathF.Abs(n) switch { < 10 => "0.###", < 1000 => "0.##", _ => "0" }, CultureInfo.InvariantCulture) is var s && s == "-0" ? "0" : s;
    }

    /// <summary>What can be typed, such as "27 to 1600 Hz".</summary>
    public string Range
    {
        get
        {
            if (Ratio) return $"1/{1 / To(0):0} to {To(1):0}, such as 1.5 or 3/2";
            var (a, b) = (Text(MathF.Min(To(0), To(1)) == To(0) ? 0 : 1), Text(To(1) >= To(0) ? 1 : 0));
            return Unit == Signed.Unit ? Unit : $"{a} to {b} {Unit}";
        }
    }

    /// <summary>Finds the knob position for typed text. The unit may be left out; kHz, ms, s and min are understood.</summary>
    public bool TryKnob(string text, out float knob)
    {
        knob = 0;
        float low = MathF.Min(To(0), To(1)), high = MathF.Max(To(0), To(1)), n;
        if (Ratio) { if (!Params.TryRatio(text, out n, low, high)) return false; }
        else
        {
            string s = text.Trim().ToLowerInvariant().Replace(',', '.').Replace('−', '-');
            int end = s.Length;
            while (end > 0 && !char.IsAsciiDigit(s[end - 1]) && s[end - 1] != '.') end--;
            string unit = s[end..].Trim();
            if (!float.TryParse(s[..end], NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) return false;
            float? times = (Unit, unit) switch
            {
                (_, "") => 1,
                ("Hz", "hz") or ("%", "%") or ("ms", "ms") or ("dB", "db") or ("semitones", "st") => 1,
                ("Hz", "k" or "khz") or ("ms", "s" or "sec") => 1000,
                ("seconds", "s" or "sec" or "seconds") => 1,
                ("seconds", "ms") => 0.001f,
                ("seconds", "m" or "min") => 60,
                _ => null,
            };
            if (times is null) return false;
            n *= times.Value;
        }
        // The ends are shown rounded, so typing one of them has to work.
        float near = MathF.Max(MathF.Abs(n) * 0.005f, 0.0005f);
        if (!(n >= low - near && n <= high + near)) return false;
        bool rising = To(1) > To(0);
        if (n <= low) { knob = rising ? 0 : 1; return true; }
        if (n >= high) { knob = rising ? 1 : 0; return true; }
        float from = 0, to = 1;
        for (int i = 0; i < 40; i++)
        {
            float middle = (from + to) / 2;
            if (To(middle) < n == rising) from = middle; else to = middle;
        }
        knob = (from + to) / 2;
        return true;
    }
}
