namespace DroneSynth.Core;

public readonly record struct MidiMessage(int Status, int Data1, int Data2)
{
    public bool IsNoteOn => (Status & 0xF0) == 0x90 && Data2 > 0;
    public bool IsNoteOff => (Status & 0xF0) == 0x80 || ((Status & 0xF0) == 0x90 && Data2 == 0);
    public bool IsControlChange => (Status & 0xF0) == 0xB0;
    public bool IsPitchBend => (Status & 0xF0) == 0xE0;
}

/// <summary>Turns a raw MIDI byte stream into messages, handling running status, real-time bytes and SysEx.</summary>
public sealed class MidiParser
{
    private int _status, _d1 = -1;

    public bool Feed(byte b, out MidiMessage message)
    {
        message = default;
        if (b >= 0xF8) return false;                              // clock etc. may appear anywhere
        if (b >= 0xF0) { _status = 0; _d1 = -1; return false; }   // system messages end running status
        if (b >= 0x80) { _status = b; _d1 = -1; return false; }
        if (_status == 0) return false;
        if ((_status & 0xF0) is 0xC0 or 0xD0) { message = new(_status, b, 0); return true; }
        if (_d1 < 0) { _d1 = b; return false; }
        message = new(_status, _d1, b);
        _d1 = -1;
        return true;
    }
}

/// <summary>A source of MIDI. Messages arrive on a background thread.</summary>
public interface IMidiInput : IDisposable
{
    /// <summary>Names of the open devices.</summary>
    IReadOnlyList<string> Devices { get; }
    event Action<MidiMessage>? Received;
    /// <summary>Closes and reopens every device, to pick up newly connected ones.</summary>
    void Rescan();
}

/// <summary>Finds and connects wireless MIDI keyboards. Changes arrive from other threads.</summary>
public interface IWirelessMidi
{
    bool Searching { get; }
    /// <summary>What went wrong or has to be done first, or null.</summary>
    string? Problem { get; }
    IReadOnlyList<(string Id, string Name, bool Connecting, bool Connected)> Found { get; }
    void Search();
    void StopSearching();
    /// <summary>Connects, or disconnects when it is connected already.</summary>
    void Toggle(string id);
}

/// <summary>Live external audio for AUX IN.</summary>
public interface IAuxInput
{
    bool Enabled { get; }
    /// <summary>Turns capture on or off. Returns an error message, or null when it worked.</summary>
    string? SetEnabled(bool on);
}
