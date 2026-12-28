using System.Runtime.InteropServices;
using DroneSynth.Core;

namespace DroneSynth.Desktop;

/// <summary>
/// Plays the engine through OpenAL (the library MonoGame already ships) from its own thread, so moving the window
/// or a slow frame can't interrupt the sound. Also captures the default recording device for AUX IN.
/// </summary>
internal sealed unsafe class OpenAlAudio : IAuxInput, IDisposable
{
    private const int Frames = 512, Buffers = 4; // about 43 ms queued
    private const int MonoFloat = 0x10010, StereoFloat = 0x10011;
    private const int SourceState = 0x1010, Playing = 0x1012, BuffersProcessed = 0x1016;
    private const int CaptureSamples = 0x312, Connected = 0x313;

    private readonly SynthEngine _engine;
    private readonly Thread? _thread;
    private readonly float[] _mix = new float[Frames * 2], _aux = new float[Frames];
    private readonly object _captureLock = new();
    private nint _capture;
    private volatile bool _stop;

    /// <summary>Short text for the title bar.</summary>
    public string Status { get; private set; } = "STARTING";
    public bool Enabled => _capture != 0;

    /// <param name="play">False when something else plays the sound and only <see cref="Render"/> and the live input are wanted.</param>
    public OpenAlAudio(SynthEngine engine, bool play = true)
    {
        _engine = engine;
        if (!play) return;
        _thread = new Thread(Run) { IsBackground = true, Name = "Audio", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    private void Run()
    {
        while (!_stop)
        {
            try { Play(); }
            catch (DllNotFoundException) { Status = "NO AUDIO: OpenAL missing"; RunSilently(int.MaxValue); return; }
            if (!_stop) RunSilently(3000); // then look for a device again
        }
    }

    /// <summary>Keeps the synth and displays moving without a sound device.</summary>
    private void RunSilently(int milliseconds)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (long done = 0; !_stop && clock.ElapsedMilliseconds < milliseconds;)
        {
            if (done < clock.Elapsed.TotalSeconds * SynthEngine.SampleRate) { Render(_mix); done += Frames; }
            else Thread.Sleep(2);
        }
    }

    /// <summary>Makes the next <see cref="Frames"/> frames, with live input if it is on.</summary>
    public void Render(float[] mix)
    {
        bool aux = false;
        lock (_captureLock)
        {
            if (_capture != 0)
            {
                int ready = 0;
                Al.alcGetIntegerv(_capture, CaptureSamples, 1, &ready);
                fixed (float* p = _aux)
                {
                    // Discard any backlog so the input stays live.
                    while (ready > Frames * 6) { Al.alcCaptureSamples(_capture, p, Frames); ready -= Frames; }
                    if (ready >= Frames) { Al.alcCaptureSamples(_capture, p, Frames); aux = true; }
                }
            }
        }
        _engine.Process(mix, aux ? _aux : default);
    }

    private void Play()
    {
        nint device = Al.alcOpenDevice(null);
        if (device == 0) { Status = "NO AUDIO DEVICE"; return; }
        int* attributes = stackalloc int[] { 0x1007, SynthEngine.SampleRate, 0 }; // ALC_FREQUENCY
        nint context = Al.alcCreateContext(device, attributes);
        // A context for this thread only, so MonoGame's own audio can't take it over.
        var setThreadContext = (delegate* unmanaged[Cdecl]<nint, byte>)Al.alcGetProcAddress(device, "alcSetThreadContext");
        bool current = context != 0 && (setThreadContext != null ? setThreadContext(context) : Al.alcMakeContextCurrent(context)) != 0;
        uint source = 0;
        uint* buffers = stackalloc uint[Buffers];
        if (current)
        {
            Al.alGetError();
            Al.alGenSources(1, &source);
            Al.alGenBuffers(Buffers, buffers);
            for (int i = 0; i < Buffers; i++) Queue(source, buffers[i]);
            Al.alSourcePlay(source);
        }
        if (!current || Al.alGetError() != 0) Status = "AUDIO ERROR";
        else
        {
            Status = "48 kHz";
            while (!_stop)
            {
                int alive = 1, done = 0, state = 0;
                Al.alcGetIntegerv(device, Connected, 1, &alive);
                if (alive == 0) { Status = "AUDIO DEVICE LOST"; break; }
                Al.alGetSourcei(source, BuffersProcessed, &done);
                if (done == 0) { Thread.Sleep(2); continue; }
                while (done-- > 0)
                {
                    uint b;
                    Al.alSourceUnqueueBuffers(source, 1, &b);
                    Queue(source, b);
                }
                Al.alGetSourcei(source, SourceState, &state);
                if (state != Playing) Al.alSourcePlay(source); // ran dry: start again
            }
        }
        if (current)
        {
            Al.alDeleteSources(1, &source);
            Al.alDeleteBuffers(Buffers, buffers);
            if (setThreadContext != null) setThreadContext(0); else Al.alcMakeContextCurrent(0);
        }
        if (context != 0) Al.alcDestroyContext(context);
        Al.alcCloseDevice(device);
    }

    private void Queue(uint source, uint buffer)
    {
        Render(_mix);
        fixed (float* p = _mix) Al.alBufferData(buffer, StereoFloat, p, _mix.Length * sizeof(float), SynthEngine.SampleRate);
        Al.alSourceQueueBuffers(source, 1, &buffer);
    }

    public string? SetEnabled(bool on)
    {
        lock (_captureLock)
        {
            if (_capture != 0)
            {
                Al.alcCaptureStop(_capture);
                Al.alcCaptureCloseDevice(_capture);
                _capture = 0;
            }
            if (!on) return null;
            try { _capture = Al.alcCaptureOpenDevice(null, SynthEngine.SampleRate, MonoFloat, Frames * 16); }
            catch (DllNotFoundException) { }
            if (_capture == 0) return "No microphone or line input found";
            Al.alcCaptureStart(_capture);
            return null;
        }
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(2000);
        SetEnabled(false);
    }

    private static class Al
    {
        private const string Lib = "openal";
        private const CallingConvention C = CallingConvention.Cdecl;
        [DllImport(Lib, CallingConvention = C)] public static extern nint alcOpenDevice([MarshalAs(UnmanagedType.LPUTF8Str)] string? name);
        [DllImport(Lib, CallingConvention = C)] public static extern byte alcCloseDevice(nint device);
        [DllImport(Lib, CallingConvention = C)] public static extern nint alcCreateContext(nint device, int* attributes);
        [DllImport(Lib, CallingConvention = C)] public static extern void alcDestroyContext(nint context);
        [DllImport(Lib, CallingConvention = C)] public static extern byte alcMakeContextCurrent(nint context);
        [DllImport(Lib, CallingConvention = C)] public static extern nint alcGetProcAddress(nint device, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport(Lib, CallingConvention = C)] public static extern void alcGetIntegerv(nint device, int param, int size, int* values);
        [DllImport(Lib, CallingConvention = C)] public static extern nint alcCaptureOpenDevice([MarshalAs(UnmanagedType.LPUTF8Str)] string? name, uint rate, int format, int size);
        [DllImport(Lib, CallingConvention = C)] public static extern byte alcCaptureCloseDevice(nint device);
        [DllImport(Lib, CallingConvention = C)] public static extern void alcCaptureStart(nint device);
        [DllImport(Lib, CallingConvention = C)] public static extern void alcCaptureStop(nint device);
        [DllImport(Lib, CallingConvention = C)] public static extern void alcCaptureSamples(nint device, void* buffer, int samples);
        [DllImport(Lib, CallingConvention = C)] public static extern int alGetError();
        [DllImport(Lib, CallingConvention = C)] public static extern void alGenSources(int n, uint* sources);
        [DllImport(Lib, CallingConvention = C)] public static extern void alDeleteSources(int n, uint* sources);
        [DllImport(Lib, CallingConvention = C)] public static extern void alGenBuffers(int n, uint* buffers);
        [DllImport(Lib, CallingConvention = C)] public static extern void alDeleteBuffers(int n, uint* buffers);
        [DllImport(Lib, CallingConvention = C)] public static extern void alBufferData(uint buffer, int format, void* data, int size, int rate);
        [DllImport(Lib, CallingConvention = C)] public static extern void alSourceQueueBuffers(uint source, int n, uint* buffers);
        [DllImport(Lib, CallingConvention = C)] public static extern void alSourceUnqueueBuffers(uint source, int n, uint* buffers);
        [DllImport(Lib, CallingConvention = C)] public static extern void alSourcePlay(uint source);
        [DllImport(Lib, CallingConvention = C)] public static extern void alGetSourcei(uint source, int param, int* value);
    }
}
