using Android.Content;
using Android.Media.Midi;
using DroneSynth.Core;

namespace DroneSynth.Android;

/// <summary>Listens to every connected MIDI device (USB or paired Bluetooth).</summary>
internal sealed class AndroidMidi : Java.Lang.Object, IMidiInput, MidiManager.IOnDeviceOpenedListener
{
    private readonly MidiManager? _manager;
    private readonly object _lock = new();
    private readonly List<(string Name, MidiDevice Device, MidiOutputPort Port)> _open = [];
    private readonly Watcher? _watcher;

    public event Action<MidiMessage>? Received;
    public IReadOnlyList<string> Devices { get { lock (_lock) return _open.Select(d => d.Name).ToArray(); } }

    public AndroidMidi(Context context)
    {
        _manager = context.GetSystemService(Context.MidiService) as MidiManager; // null on phones without MIDI
        if (_manager is null) return;
        _watcher = new Watcher(this);
#pragma warning disable CA1422 // the newer calls need Android 13
        _manager.RegisterDeviceCallback(_watcher, null);
#pragma warning restore CA1422
        Rescan();
    }

    public void Rescan()
    {
        if (_manager is null) return;
        CloseAll();
#pragma warning disable CA1422
        foreach (var info in _manager.GetDevices() ?? [])
#pragma warning restore CA1422
            if (info.OutputPortCount > 0) _manager.OpenDevice(info, this, null);
    }

    public void OnDeviceOpened(MidiDevice? device)
    {
        if (device?.OpenOutputPort(0) is not { } port) { device?.Close(); return; }
        port.Connect(new Receiver(m => Received?.Invoke(m)));
        lock (_lock) _open.Add((device.Info?.Properties?.GetString(MidiDeviceInfo.PropertyName) ?? "MIDI", device, port));
    }

    private void CloseAll()
    {
        lock (_lock)
        {
            foreach (var (_, device, port) in _open) { port.Close(); device.Close(); }
            _open.Clear();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_watcher is not null) _manager?.UnregisterDeviceCallback(_watcher);
            CloseAll();
        }
        base.Dispose(disposing);
    }

    private sealed class Watcher(AndroidMidi owner) : MidiManager.DeviceCallback
    {
        public override void OnDeviceAdded(MidiDeviceInfo? device) => owner.Rescan();
        public override void OnDeviceRemoved(MidiDeviceInfo? device) => owner.Rescan();
    }

    private sealed class Receiver(Action<MidiMessage> send) : MidiReceiver
    {
        private readonly MidiParser _parser = new();
        public override void OnSend(byte[]? message, int offset, int count, long timestamp)
        {
            for (int i = offset; i < offset + count; i++)
                if (_parser.Feed(message![i], out var m)) send(m);
        }
    }
}
