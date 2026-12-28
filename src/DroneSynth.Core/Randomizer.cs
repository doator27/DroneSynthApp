namespace DroneSynth.Core;

/// <summary>Makes random patches that stay musical: tuned intervals, slow LFOs, audible filters, safe levels.</summary>
public static class Randomizer
{
    private static readonly float[] Intervals = [0, 0, 7, 12, -12, 5, 19, 3, 10];

    public static Patch Create(Random r, Patch current)
    {
        float R(double a, double b) => (float)(a + r.NextDouble() * (b - a));
        bool Chance(double p) => r.NextDouble() < p;
        var p = current.Clone();
        p.Name = "RANDOM";
        p.Cables.Clear();

        float root = 36 * MathF.Pow(2f, r.Next(0, 24) / 12f);
        float second = root * MathF.Pow(2f, Intervals[r.Next(Intervals.Length)] / 12f) * MathF.Pow(2f, R(-0.01, 0.01));
        p[ParamId.PitchLink] = 0;
        p[ParamId.Pitch1] = Params.ExpInverse(root, Params.PitchMin, Params.PitchMax);
        p[ParamId.Pitch2] = Params.ExpInverse(MathF.Max(second, 27f), Params.PitchMin, Params.PitchMax);
        p[ParamId.HardSync] = Chance(0.15) ? 1 : 0;
        p[ParamId.LfoWave1] = r.Next(1, 8);
        p[ParamId.LfoWave2] = r.Next(1, 8);
        p[ParamId.LfoRate] = Chance(0.8) ? R(0.03, 0.4) : R(0.4, 0.75);

        for (int i = 0; i < 2; i++)
        {
            int o = i * (ParamId.XWave2 - ParamId.XWave1);
            bool toWave = Chance(0.7), hp = Chance(0.15);
            p[ParamId.DestOsc1 + i] = r.Next(2);
            p[ParamId.DestFilter1 + i] = r.Next(2);
            p[ParamId.XWave1 + o] = R(0, 1);
            p[ParamId.OscMix1 + o] = R(0, 0.8);
            p[ParamId.SubOct1 + o] = r.Next(2);
            p[ParamId.OscDest1 + o] = toWave ? 1 : 0;
            p[ParamId.OscDepth1 + o] = 0.5f + (toWave ? R(-0.4, 0.4) : R(-0.05, 0.05));
            p[ParamId.Mode1 + o] = hp ? 1 : 0;
            p[ParamId.Cutoff1 + o] = hp ? R(0.1, 0.45) : R(0.4, 0.8);
            p[ParamId.Reso1 + o] = R(0, 0.85);
            p[ParamId.CutDepth1 + o] = 0.5f + R(-0.35, 0.35);
            p[ParamId.Volume1 + o] = Chance(0.2) ? R(0.8, 0.95) : R(0.55, 0.75);
        }
        p[ParamId.DelayMix] = R(0, 0.6);
        p[ParamId.DelayTime] = R(0, 1);
        p[ParamId.DelayRepeats] = R(0.1, 0.8);
        p[ParamId.DelayDepth] = 0.5f + R(-0.12, 0.12);
        p[ParamId.DelayWave] = r.Next(2);
        p[ParamId.ReverbMix] = R(0.1, 0.7);
        p[ParamId.ReverbAlgo] = r.Next(8);

        DroneLayout.Apply(r.Next(DroneLayout.All.Length), p, 0, r); // as many drones as there were, tuned anew
        if (Chance(0.35)) p.Connect(Chance(0.5) ? Jack.Wave1Out : Jack.Wave2Out, Chance(0.5) ? Jack.Pwm1In : Jack.Pwm2In, R(0.3, 0.9));
        if (Chance(0.2)) p.Connect(Jack.Drone1Out, Jack.Cutoff2In, R(0.1, 0.6));
        return p;
    }
}
