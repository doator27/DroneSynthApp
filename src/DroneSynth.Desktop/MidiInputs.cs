using System.Runtime.InteropServices;
using DroneSynth.Core;

namespace DroneSynth.Desktop;

internal static class MidiInputs
{
    public static IMidiInput? Create() =>
        OperatingSystem.IsWindows() ? new WindowsMidi() : OperatingSystem.IsLinux() ? new LinuxMidi() : null;
}

/// <summary>Listens to every MIDI input through the Windows multimedia API.</summary>
internal sealed class WindowsMidi : IMidiInput
{
    private delegate void Callback(nint handle, uint message, nint instance, nint param1, nint param2);
    private readonly Callback _callback; // kept alive for as long as Windows may call it
    private readonly List<nint> _open = [];
    private readonly List<string> _names = [];
    public IReadOnlyList<string> Devices => _names;
    public event Action<MidiMessage>? Received;

    public WindowsMidi()
    {
        _callback = (_, message, _, data, _) =>
        {
            if (message != 0x3C3) return; // MIM_DATA
            int d = (int)data;
            Received?.Invoke(new(d & 0xFF, d >> 8 & 0x7F, d >> 16 & 0x7F));
        };
        Rescan();
    }

    public void Rescan()
    {
        Dispose();
        uint count = midiInGetNumDevs();
        for (uint i = 0; i < count; i++)
        {
            if (midiInOpen(out nint h, i, _callback, 0, 0x30000) != 0) continue; // in use by another program
            midiInStart(h);
            _open.Add(h);
            _names.Add($"MIDI {i + 1}");
        }
    }

    public void Dispose()
    {
        foreach (var h in _open) { midiInStop(h); midiInClose(h); }
        _open.Clear();
        _names.Clear();
    }

    [DllImport("winmm")] private static extern uint midiInGetNumDevs();
    [DllImport("winmm")] private static extern uint midiInOpen(out nint handle, uint device, Callback callback, nint instance, uint flags);
    [DllImport("winmm")] private static extern uint midiInStart(nint handle);
    [DllImport("winmm")] private static extern uint midiInStop(nint handle);
    [DllImport("winmm")] private static extern uint midiInClose(nint handle);
}

/// <summary>Reads ALSA raw MIDI devices (/dev/snd/midiC*D*), which covers USB controllers.</summary>
internal sealed class LinuxMidi : IMidiInput
{
    private const int NonBlock = 0x800;
    private readonly object _lock = new();
    private readonly List<string> _names = [];
    private CancellationTokenSource _stop = new();
    public IReadOnlyList<string> Devices { get { lock (_lock) return _names.ToArray(); } }
    public event Action<MidiMessage>? Received;

    public LinuxMidi() => Rescan();

    public void Rescan()
    {
        Dispose();
        _stop = new();
        if (!Directory.Exists("/dev/snd")) return;
        foreach (string path in Directory.GetFiles("/dev/snd", "midiC*D*"))
        {
            int fd = open(path, NonBlock); // read only
            if (fd < 0) continue;          // output only, or in use
            lock (_lock) _names.Add(Path.GetFileName(path));
            var token = _stop.Token;
            new Thread(() => Listen(fd, path, token)) { IsBackground = true, Name = "MIDI" }.Start();
        }
    }

    private void Listen(int fd, string path, CancellationToken stop)
    {
        var parser = new MidiParser();
        var buffer = new byte[256];
        while (!stop.IsCancellationRequested)
        {
            var p = new PollFd { Fd = fd, Events = 1 };
            int ready = poll(ref p, 1, 200);
            if (ready == 0) continue;
            nint n = ready > 0 ? read(fd, buffer, buffer.Length) : -1;
            if (n <= 0) break; // unplugged
            for (int i = 0; i < n; i++) if (parser.Feed(buffer[i], out var m)) Received?.Invoke(m);
        }
        close(fd);
        if (!stop.IsCancellationRequested) lock (_lock) _names.Remove(Path.GetFileName(path));
    }

    public void Dispose()
    {
        _stop.Cancel();
        lock (_lock) _names.Clear();
    }

    [StructLayout(LayoutKind.Sequential)] private struct PollFd { public int Fd; public short Events, Revents; }
    [DllImport("libc")] private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc")] private static extern int poll(ref PollFd fds, nuint count, int timeout);
    [DllImport("libc")] private static extern nint read(int fd, byte[] buffer, nint count);
    [DllImport("libc")] private static extern int close(int fd);
}
