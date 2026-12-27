namespace DroneSynth.Core;

/// <summary>The clock, drum machine and synth lines, with their own echo and reverb. Runs on the audio thread.</summary>
public sealed class GrooveEngine
{
    private const float Rate = SynthEngine.SampleRate;
    private readonly DrumKit _drums = new(Rate);
    private readonly SynthLine[] _lines = [new(Rate), new(Rate), new(Rate)];
    private readonly Delay _echo = new(Rate);
    private readonly Reverb _reverb = new(Rate);
    private Noise _chance = new((uint)Environment.TickCount * 31u | 1);
    private volatile Groove _groove = new();

    private bool _playing;
    private double _position; // in sixteenths since play was pressed
    private long _next;       // the next sixteenth to start
    private int _length = 16, _step = -1, _bar, _pattern, _quiet = int.MaxValue;
    private float _duck, _drumLevel, _drumReverb, _echoSeconds = 0.3f, _repeats, _pump, _swing;
    private double _speed;
    private int _algo, _scale, _root;
    private readonly float[] _echoSend = new float[Groove.LineCount], _reverbSend = new float[Groove.LineCount];

    internal void SetGroove(Groove g) => _groove = g;

    /// <summary>The step playing now, or -1 when stopped.</summary>
    public int Step => _playing ? _step : -1;
    /// <summary>Which pattern is playing.</summary>
    public int PlayingPattern => _pattern;
    /// <summary>Sixteenths since play was pressed, or -1 when stopped.</summary>
    internal long Sixteenths => _playing ? _next - 1 : -1;

    /// <summary>1 at each kick, falling quickly to 0.</summary>
    internal float Kick => _duck;
    /// <summary>High for the first half of each beat.</summary>
    internal bool Clock => _playing && _step >= 0 && _position % 4 < 2;
    internal float BassVolts => _lines[0].Volts;
    /// <summary>How much to turn the drones down right now.</summary>
    internal float DroneGain => 1f - _pump * _duck;

    /// <summary>Reads the controls. Called before each block of samples.</summary>
    internal void Prepare(float[] p)
    {
        float V(ParamId id) => p[(int)id];
        bool play = V(ParamId.Play) >= 0.5f;
        if (play && !_playing) { _position = 0; _next = 0; _bar = -1; _step = -1; }
        _playing = play;
        if (!play && _quiet > Rate * 3) return;

        _speed = Params.Bpm(V(ParamId.Tempo)) / 60.0 * 4.0 / Rate;
        _swing = V(ParamId.Swing) * 0.6f;
        _length = (int)V(ParamId.GrooveLength) + 1;
        _pump = V(ParamId.Pump);
        _drumLevel = V(ParamId.DrumLevel) * V(ParamId.DrumLevel) * 1.4f;
        _drumReverb = V(ParamId.DrumReverb) * V(ParamId.DrumReverb);
        _repeats = V(ParamId.EchoRepeats) * 0.8f;
        _echoSeconds = Params.EchoSeconds((int)V(ParamId.EchoTime), Params.Bpm(V(ParamId.Tempo)));
        (_algo, _scale, _root) = ((int)V(ParamId.ReverbAlgo), (int)V(ParamId.Scale), (int)V(ParamId.ScaleRoot));
        for (int d = 0; d < Groove.DrumCount; d++)
            _drums.Set(d, V(ParamId.DrumLevel1 + d), V(ParamId.DrumTune1 + d), V(ParamId.DrumDecay1 + d));
        for (int l = 0; l < Groove.LineCount; l++)
        {
            float L(ParamId first) => p[(int)first + l * Params.LineStride];
            bool on = L(ParamId.LineOn1) < 0.5f;
            _lines[l].Set(L(ParamId.LineWave1), L(ParamId.LineCutoff1), L(ParamId.LineReso1), L(ParamId.LineEnv1),
                L(ParamId.LineAttack1), L(ParamId.LineDecay1), on ? L(ParamId.LineLevel1) : 0f);
            _echoSend[l] = L(ParamId.LineEcho1);
            _reverbSend[l] = L(ParamId.LineReverb1);
        }
    }

    internal (float L, float R) Sample(float[] p)
    {
        if (_playing)
        {
            // Swing delays every second sixteenth.
            if (_position >= _next + ((_next & 1) == 1 ? _swing : 0f)) StartStep(p);
            _position += _speed;
        }
        else if (_quiet > Rate * 3) return (0f, 0f); // nothing left to hear: rest until play is pressed

        _duck *= 0.99985f; // about 0.15 s
        _drums.Step(out float left, out float right);
        left *= _drumLevel; right *= _drumLevel;
        float room = (left + right) * 0.5f * _drumReverb, echo = 0f;
        for (int i = 0; i < _lines.Length; i++)
        {
            float x = _lines[i].Step();
            left += x; right += x;
            echo += x * _echoSend[i];
            room += x * _reverbSend[i];
        }
        float wet = _echo.Step(echo, _echoSeconds, _repeats, false);
        var (rl, rr) = _reverb.Step(room + wet * 0.3f, _algo);
        left += wet * 0.8f + rl; right += wet * 0.8f + rr;

        if (!float.IsFinite(left + right)) { Reset(); return (0f, 0f); }
        _quiet = _playing || MathF.Abs(left) + MathF.Abs(right) > 1e-4f ? 0 : _quiet + 1;
        return (left, right);
    }

    private void StartStep(float[] p)
    {
        long n = _next++;
        _step++;
        if (_step >= _length || _bar < 0)
        {
            _step = 0;
            _bar++;
            // Pattern changes wait for the start of a bar.
            int chain = (int)p[(int)ParamId.Chain];
            _pattern = chain == 0 ? (int)p[(int)ParamId.Pattern] : _bar % (chain + 1);
        }
        var pattern = _groove[_pattern];
        for (int d = 0; d < Groove.DrumCount; d++)
        {
            var hit = pattern.Drums[d, _step];
            if (hit == Hit.Off || (hit == Hit.Maybe && _chance.Next() < 0f)) continue;
            if (d == 0) _duck = 1f; // a silenced kick still pumps the drones
            if (p[(int)ParamId.DrumOn1 + d] < 0.5f) _drums.Trigger(d, hit == Hit.Accent ? 1f : 0.7f);
        }
        for (int l = 0; l < Groove.LineCount; l++)
        {
            var note = pattern.Notes[l, _step];
            if (!note.IsRest) _lines[l].Play(note, (int)p[(int)ParamId.LineChord1 + l * Params.LineStride], _scale, _root);
        }
    }

    internal void Reset()
    {
        _drums.Reset();
        foreach (var l in _lines) l.Reset();
        _echo.Reset();
        _reverb.Clear();
        _duck = 0f;
    }
}
