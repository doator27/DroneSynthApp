using System.Diagnostics;
using System.Runtime.InteropServices;
using Android.Media;
using Android.OS;
using DroneSynth.Core;
using DroneSynth.Desktop;
using Java.Nio;
using Encoding = Android.Media.Encoding;

namespace DroneSynth.Android;

/// <summary>
/// Plays the synth through Android's own player. On screen only a moment is kept ready, so controls and keys answer at once. With the
/// screen off or another app in front it works well ahead instead: Android then moves the app to slow processor cores and wakes it late,
/// and a second in hand hides that.
/// </summary>
internal sealed class AndroidAudio : IDisposable
{
    private const int Frames = 512, FrameBytes = 2 * sizeof(float), Rate = SynthEngine.SampleRate;
    private const int Ahead = Rate * 3 / 2, Refill = Rate * 3 / 4; // in the background: filled up to, and from

    private readonly SynthEngine _engine;
    private readonly OpenAlAudio _input;
    private readonly Func<bool> _mayWorkAhead;
    private readonly Thread _thread;
    private readonly float[] _mix = new float[Frames * 2];
    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _stop, _hush;

    private const int Least = Frames * 4, Enough = Frames * 6, TooMuch = Rate / 3;
    private int _near = Enough; // kept ready on screen; grows on a phone that needs more

    /// <summary>Whether the sound goes to Bluetooth headphones or a Bluetooth speaker.</summary>
    public bool Wireless { get; private set; }
    private int _route = -1;

    // How it's going, on screen and in the background
    private readonly double[] _busy = new double[2];
    private readonly int[] _gaps = new int[2];

    /// <summary>Short state for the top of the screen.</summary>
    public string Status { get; private set; } = "Starting";
    /// <summary>How hard the phone works and how often the sound has run dry.</summary>
    public string Detail => $"Sound: {_busy[0]:0%} busy, {Count(_gaps[0])}" + (_busy[1] > 0 ? $". In the background: {_busy[1]:0%} busy, {Count(_gaps[1])}" : "");
    private static string Count(int gaps) => gaps == 0 ? "no gaps" : gaps == 1 ? "1 gap" : $"{gaps} gaps";

    /// <param name="input">Live input; its own player must be off.</param>
    /// <param name="mayWorkAhead">Whether nobody is touching the controls or playing keys.</param>
    public AndroidAudio(SynthEngine engine, OpenAlAudio input, Func<bool> mayWorkAhead)
    {
        (_engine, _input, _mayWorkAhead) = (engine, input, mayWorkAhead);
        _thread = new Thread(Run) { IsBackground = true, Name = "Audio" };
        _thread.Start();
    }

    /// <summary>Drops what is waiting to be played. For when it has to be silent now, such as when headphones are unplugged.</summary>
    public void Hush() { _hush = true; _wake.Set(); }
    /// <summary>Looks again at whether it may work ahead.</summary>
    public void Wake() => _wake.Set();

    private void Run()
    {
        global::Android.OS.Process.SetThreadPriority(global::Android.OS.ThreadPriority.UrgentAudio);
        while (!_stop)
        {
            try { Play(); }
            catch (Java.Lang.Exception e) { Status = "Sound error"; global::Android.Util.Log.Warn("DroneSynth", $"Sound: {e}"); }
            if (!_stop) _wake.WaitOne(1000); // then try again
        }
    }

    private void Play()
    {
        int least = AudioTrack.GetMinBufferSize(Rate, ChannelOut.Stereo, Encoding.PcmFloat) / FrameBytes;
        // Android asks for a lot here, most of all with Bluetooth. Less is usually fine, and it grows when it isn't.
        int usual = Math.Clamp(least, Least, Enough), near = _near = usual, all = Math.Max(Ahead, near);
        using var kind = new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Music)!.Build()!;
        using var format = new AudioFormat.Builder().SetSampleRate(Rate)!.SetChannelMask(ChannelOut.Stereo)!.SetEncoding(Encoding.PcmFloat)!.Build()!;
        using var track = new AudioTrack.Builder().SetAudioAttributes(kind)!.SetAudioFormat(format)!.SetBufferSizeInBytes(all * FrameBytes)!.SetTransferMode(AudioTrackMode.Stream)!
            .SetPerformanceMode(AudioTrackPerformanceMode.LowLatency)!.Build()!; // keeps clear of the slow path some phones use for music
        if (track.State != AudioTrackState.Initialized) { Status = "No sound"; track.Release(); return; }
        // Memory both sides see, so that nothing is copied or left for the garbage collector.
        using var buffer = ByteBuffer.AllocateDirect(Frames * FrameBytes)!;
        nint bytes = buffer.GetDirectBufferAddress();
        track.SetBufferSizeInFrames(near);
        if (OperatingSystem.IsAndroidVersionAtLeast(31)) track.SetStartThresholdInFrames(near); // otherwise it would wait for the whole buffer
        track.Play();
        Status = "48 kHz";

        bool ahead = false;
        int gapsBefore = track.UnderrunCount, driest = gapsBefore, playedBefore = 0;
        using var stamp = new AudioTimestamp();
        long asked = 0, lastDry = 0;
        long begun = Stopwatch.GetTimestamp(), written = 0, played = 0, working = 0, rendered = 0, logged = Stopwatch.GetTimestamp();
        while (!_stop)
        {
            if (_hush)
            {
                _hush = false;
                track.Pause();
                track.Flush();
                track.Play();
                (written, played, playedBefore) = (0, 0, track.PlaybackHeadPosition);
                _engine.Listening.Reset();
            }
            if (_mayWorkAhead() is var may && may != ahead) track.SetBufferSizeInFrames((ahead = may) ? all : near);

            // With plenty waiting the processor may rest, then fills up in one go. That also uses less battery.
            int at = track.PlaybackHeadPosition;
            played += unchecked((uint)(at - playedBefore));
            playedBefore = at;
            if (ahead && written - played > all - Frames * 2)
            {
                _wake.WaitOne((all - Refill) * 1000 / Rate);
                continue;
            }

            long start = Stopwatch.GetTimestamp();
            _input.Render(_mix);
            Marshal.Copy(_mix, 0, bytes, _mix.Length);
            working += Stopwatch.GetTimestamp() - start;
            rendered += Frames;
            buffer.Rewind();
            int done = track.Write(buffer, Frames * FrameBytes, WriteMode.Blocking);
            if (done < 0) break; // the player has gone, such as when the sound system restarts: make another
            written += done / FrameBytes;
            if (Stopwatch.GetElapsedTime(asked).TotalMilliseconds > 200)
            {
                asked = Stopwatch.GetTimestamp();
                ReportDelay(track, stamp, written, written - played);
                if (Route(track)) // other headphones or the speaker: start small again
                {
                    near = _near = usual;
                    if (!ahead) track.SetBufferSizeInFrames(near);
                }
            }

            // Running dry on screen twice within half a minute: keep a little more ready, up to a third of a second.
            // The first seconds, when everything loads, don't count, and neither does a single hiccup.
            if (!ahead && track.UnderrunCount is var dry && dry > driest)
            {
                driest = dry;
                bool again = lastDry != 0 && Stopwatch.GetElapsedTime(lastDry).TotalSeconds < 30;
                if (Stopwatch.GetElapsedTime(begun).TotalSeconds > 5) lastDry = Stopwatch.GetTimestamp();
                if (again && near < TooMuch)
                {
                    near = _near = Math.Min(TooMuch, near + near / 3);
                    track.SetBufferSizeInFrames(near);
                }
            }

            if (rendered < Rate * 2) continue;
            int place = ahead ? 1 : 0, gaps = track.UnderrunCount;
            double busy = working / (double)Stopwatch.Frequency / (rendered / (double)Rate);
            _busy[place] = _busy[place] == 0 ? busy : _busy[place] + (busy - _busy[place]) * 0.3;
            _gaps[place] += gaps - gapsBefore;
            (working, rendered, gapsBefore) = (0, 0, gaps);
            if (Stopwatch.GetElapsedTime(logged).TotalSeconds < 10) continue;
            logged = Stopwatch.GetTimestamp();
            global::Android.Util.Log.Info("DroneSynth", $"{(ahead ? "Ahead" : "Near")} {(written - played) * 1000 / Rate} ms, heard after {_engine.Listening.Behind * 1000 / Rate} ms{(Wireless ? " by Bluetooth" : "")}. {Detail}");
        }
        track.Pause();
        track.Flush();
        track.Release();
    }

    /// <summary>Tells the engine how much of what it made is still on its way to the ear, as far as Android knows.</summary>
    private void ReportDelay(AudioTrack track, AudioTimestamp stamp, long written, long waiting)
    {
        double unheard = waiting;
        if (track.GetTimestamp(stamp))
        {
            double since = (Java.Lang.JavaSystem.NanoTime() - stamp.NanoTime) * 1e-9;
            double late = written - (stamp.FramePosition + since * Rate);
            // Just after a pause or a change of headphones the answer can be an old one.
            if (since is >= -1 and < 5 && late > 0 && late < waiting + Rate * 2) unheard = Math.Max(late, 0);
        }
        _engine.Listening.Report(unheard);
    }

    /// <summary>Looks where the sound goes. True when that has changed.</summary>
    private bool Route(AudioTrack track)
    {
        using var device = track.RoutedDevice;
        if (device is null || device.Id == _route) return false;
        bool changed = _route >= 0;
        _route = device.Id;
        Wireless = (int)device.Type is 8 or 23 or 26 or 27; // A2DP, hearing aids, LE headphones and speakers
        return changed;
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        _thread.Join(2000);
    }
}
