using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.Content.PM;
using Android.Media.Midi;
using Android.OS;
using DroneSynth.Core;

namespace DroneSynth.Android;

/// <summary>Listens to every MIDI device: USB ones by themselves, Bluetooth ones once chosen from the list.</summary>
internal sealed class AndroidMidi : Java.Lang.Object, IMidiInput, IWirelessMidi, MidiManager.IOnDeviceOpenedListener
{
    /// <summary>What every Bluetooth MIDI instrument announces itself with.</summary>
    private const string MidiService = "03B80E5A-EDE8-4B33-A751-6CE34EC4C700";
    internal const int PermissionRequest = 2;
    private readonly Activity _activity;
    private readonly MidiManager? _manager;
    private readonly Handler _handler = new(Looper.MainLooper!);
    private readonly object _lock = new();
    private readonly List<(int Id, string Name, string? Address, MidiDevice Device, MidiOutputPort Port)> _open = [];
    private readonly List<(string Address, string Name, BluetoothDevice Device)> _found = [];
    private readonly HashSet<string> _connecting = [];
    private readonly Watcher? _watcher;
    private Scan? _scan;
    private volatile string? _problem;

    public event Action<MidiMessage>? Received;
    public IReadOnlyList<string> Devices { get { lock (_lock) return _open.Select(d => d.Name).ToArray(); } }

    public AndroidMidi(Activity activity)
    {
        _activity = activity;
        _manager = activity.GetSystemService(Context.MidiService) as MidiManager; // null on phones without MIDI
        if (_manager is null) return;
        _watcher = new Watcher(this);
#pragma warning disable CA1422 // the newer calls need Android 13
        _manager.RegisterDeviceCallback(_watcher, _handler);
#pragma warning restore CA1422
        OpenNew();
    }

    public void Rescan()
    {
        CloseAll();
        OpenNew();
    }

    /// <summary>Opens every device that isn't open yet, leaving the others alone: closing a Bluetooth one would hang up on it.</summary>
    private void OpenNew()
    {
        if (_manager is null) return;
#pragma warning disable CA1422
        foreach (var info in _manager.GetDevices() ?? [])
#pragma warning restore CA1422
        {
            lock (_lock) if (_open.Any(d => d.Id == info.Id)) continue;
            if (info.OutputPortCount > 0) _manager.OpenDevice(info, this, _handler);
        }
    }

    public void OnDeviceOpened(MidiDevice? device) => Add(device, null);

    private bool Add(MidiDevice? device, string? address)
    {
        if (device?.Info is not { } info) return false;
        lock (_lock)
        {
            int i = _open.FindIndex(d => d.Id == info.Id);
            if (i >= 0) // both the list and Android's own notice opened it
            {
                if (address is not null) _open[i] = _open[i] with { Address = address };
                device.Close();
                return true;
            }
            if (device.OpenOutputPort(0) is not { } port) { device.Close(); return false; }
            port.Connect(new Receiver(m => Received?.Invoke(m)));
            _open.Add((info.Id, info.Properties?.GetString(MidiDeviceInfo.PropertyName) ?? "MIDI", address, device, port));
            return true;
        }
    }

    private void Remove(Func<int, string?, bool> which)
    {
        lock (_lock)
            foreach (var d in _open.Where(d => which(d.Id, d.Address)).ToList())
            {
                _open.Remove(d);
                try { d.Port.Close(); d.Device.Close(); } catch (Java.IO.IOException) { } // it has gone already
            }
    }
    private void CloseAll() => Remove((_, _) => true);

    // ---- Bluetooth ------------------------------------------------------------------------------------------

    public bool Searching => _scan is not null;
    public string? Problem => _problem;
    public IReadOnlyList<(string Id, string Name, bool Connecting, bool Connected)> Found
    {
        get { lock (_lock) return [.. _found.Select(d => (d.Address, d.Name, _connecting.Contains(d.Address), _open.Any(o => o.Address == d.Address)))]; }
    }

    /// <summary>Before Android 12 looking for Bluetooth devices counts as finding out where you are.</summary>
    private static string[] Permissions => OperatingSystem.IsAndroidVersionAtLeast(31)
        ? [global::Android.Manifest.Permission.BluetoothScan, global::Android.Manifest.Permission.BluetoothConnect]
        : [global::Android.Manifest.Permission.AccessFineLocation];

    public void Search() => _activity.RunOnUiThread(() =>
    {
        if (_scan is not null) return;
        if (_manager is null || !_activity.PackageManager!.HasSystemFeature(PackageManager.FeatureBluetoothLe)) { _problem = "This phone can't use Bluetooth MIDI."; return; }
        if (Permissions.Any(p => _activity.CheckSelfPermission(p) != Permission.Granted))
        {
            _problem = OperatingSystem.IsAndroidVersionAtLeast(31) ? "Allow nearby devices so the app can find your keyboard." : "Allow location: this version of Android needs it to look for Bluetooth devices. The app doesn't use where you are.";
            _activity.RequestPermissions(Permissions, PermissionRequest);
            return;
        }
        try
        {
            var adapter = (_activity.GetSystemService(Context.BluetoothService) as BluetoothManager)?.Adapter;
            if (adapter is not { IsEnabled: true } || adapter.BluetoothLeScanner is not { } scanner) { _problem = "Switch Bluetooth on, then look again."; return; }
            _problem = null;
            var scan = new Scan(this, scanner);
            using var filter = new ScanFilter.Builder().SetServiceUuid(ParcelUuid.FromString(MidiService))!.Build()!;
            using var settings = new ScanSettings.Builder().SetScanMode(global::Android.Bluetooth.LE.ScanMode.LowLatency)!.Build()!;
            scanner.StartScan([filter], settings, scan);
            _scan = scan;
            _handler.PostDelayed(() => { if (_scan == scan) StopSearching(); }, 30000); // looking uses a lot of battery
        }
        catch (Java.Lang.Exception e) { _problem = $"Couldn't look for keyboards: {e.Message}"; }
    });

    /// <summary>The answer to the question about permission.</summary>
    internal void OnPermission(bool granted)
    {
        if (granted) Search();
        else _problem = "Without that permission Android won't let the app look for Bluetooth keyboards. You can allow it in Android's settings for this app.";
    }

    public void StopSearching() => _activity.RunOnUiThread(() =>
    {
        if (_scan is not { } scan) return;
        _scan = null;
        try { scan.Scanner.StopScan(scan); } catch (Java.Lang.Exception) { } // Bluetooth was switched off meanwhile
    });

    public void Toggle(string id) => _activity.RunOnUiThread(() =>
    {
        BluetoothDevice? device;
        lock (_lock)
        {
            if (_connecting.Contains(id)) return;
            device = _found.FirstOrDefault(d => d.Address == id).Device;
            if (_open.Any(d => d.Address == id)) device = null;
            else _connecting.Add(id);
        }
        if (device is null) { Remove((_, address) => address == id); lock (_lock) _connecting.Remove(id); return; }
        StopSearching(); // connecting works better when not looking
        _problem = null;
        try { _manager!.OpenBluetoothDevice(device, new Opened(this, id), _handler); }
        catch (Java.Lang.Exception e) { OnConnected(null, id, e.Message); }
        _handler.PostDelayed(() => { lock (_lock) if (!_connecting.Remove(id)) return; _problem = "The keyboard didn't answer. Make sure it is on and not connected to something else."; }, 20000);
    });

    private void OnConnected(MidiDevice? device, string address, string? error = null)
    {
        lock (_lock) _connecting.Remove(address);
        _problem = Add(device, address) ? null : $"Couldn't connect{(error is null ? "" : $": {error}")}. Make sure the keyboard is on and not connected to something else.";
    }

    private void OnFound(BluetoothDevice device, string? name)
    {
        if (device.Address is not { } address) return;
        lock (_lock)
        {
            int i = _found.FindIndex(d => d.Address == address);
            if (i < 0) _found.Add((address, name ?? "Bluetooth keyboard", device));
            else if (name is not null) _found[i] = (address, name, device);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopSearching();
            if (_watcher is not null) _manager?.UnregisterDeviceCallback(_watcher);
            _handler.RemoveCallbacksAndMessages(null);
            CloseAll();
        }
        base.Dispose(disposing);
    }

    private sealed class Watcher(AndroidMidi owner) : MidiManager.DeviceCallback
    {
        public override void OnDeviceAdded(MidiDeviceInfo? device) => owner.OpenNew();
        public override void OnDeviceRemoved(MidiDeviceInfo? device) { if (device is not null) owner.Remove((id, _) => id == device.Id); }
    }

    private sealed class Opened(AndroidMidi owner, string address) : Java.Lang.Object, MidiManager.IOnDeviceOpenedListener
    {
        public void OnDeviceOpened(MidiDevice? device) => owner.OnConnected(device, address);
    }

    private sealed class Scan(AndroidMidi owner, BluetoothLeScanner scanner) : ScanCallback
    {
        public BluetoothLeScanner Scanner { get; } = scanner;
        public override void OnScanResult(ScanCallbackType callbackType, ScanResult? result)
        {
            if (result?.Device is { } device) owner.OnFound(device, result.ScanRecord?.DeviceName);
        }
        public override void OnScanFailed(ScanFailure errorCode)
        {
            owner._problem = $"Android couldn't look for keyboards ({errorCode}). Switch Bluetooth off and on, then try again.";
            owner._scan = null;
        }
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
