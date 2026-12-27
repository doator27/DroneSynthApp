# Drone Synth

A software drone synthesizer with a DOS text-mode front panel, modelled on the controls and ranges of the
Stylophone CPM DS-2. Written in C# with [SadConsole](https://sadconsole.com/). Runs on Windows and Linux.

This is an independent project, not affiliated with or endorsed by Dubreq/Stylophone.

## Run

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet run -c Release --project src/DroneSynth.Desktop
dotnet test -c Release
```

Build a single file that needs no .NET install (use `linux-x64` for Linux):

```bash
dotnet publish src/DroneSynth.Desktop -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Presets, recordings and settings are kept in `%APPDATA%\DroneSynth` (Windows) or `~/.config/DroneSynth` (Linux).
Start with `--data <folder>` to use another place.

## Controls

| Mouse | |
|---|---|
| Drag a knob up/down, or scroll | Adjust (Shift = fine) |
| Double-click a knob | Default value |
| Click a switch or selector | Change it |
| Drag from jack to jack | Patch a cable |
| Scroll on an input jack | Cable level, -100% to +100% |
| Right-click a jack / the piano | Unplug / return to neutral pitch |
| Click the display | Fill the screen |

| Keyboard | |
|---|---|
| Arrows, Tab, 1-6 | Select a control or section |
| W/S, +/-, PgUp/PgDn | Adjust (Shift fine, Ctrl coarse) |
| Home, End, Del | Minimum, maximum, default |
| Enter | Use a switch, button or jack |
| F1-F12 | Help, presets, save, random, record, play keys, MIDI learn, cables, live input, display, full screen, mute |
| F6, then Z-M and Q-P | Play notes; `[` `]` change octave |
| Ctrl+Z, Ctrl+S, Ctrl+Q | Undo, save preset, quit |

The drones never stop: notes only move their pitch, and middle C leaves the PITCH knobs as set.
VOLUME is what you hear; MAIN OUT also sets the recorded level.

## What follows the hardware, and what doesn't

From the DS-2 manual: every knob, switch and jack; pitch 27 Hz-1.6 kHz, cutoff 15 Hz-12 kHz, LFO 0.02-70 Hz, delay
70-450 ms, reverb decay 0.5-2 s; 12 dB/oct filters; 1 V/oct pitch; jack voltages; the 14 LFO waves and 8 reverbs.

The manual doesn't give these, so they are estimates (some read from its icons): the exact LFO wave curves, how far
each LFO DEPTH knob reaches, the CV scaling of RATE, PWM and CUTOFF, how the X-WAVE blend is levelled, and the reverb
algorithms' internals. They have not been compared with a real unit.

Added in software: presets, WAV recording, random patches, undo, EVOLVE (slow automatic movement), glide, note input,
MIDI with learn, clean/analog sound, live input to AUX IN, cable levels, and the displays.

## Code

| Project | |
|---|---|
| `DroneSynth.Core` | Sound engine, patches, presets, recorder. No dependencies |
| `DroneSynth.UI` | Panel, input and displays. Uses SadConsole only, no desktop code |
| `DroneSynth.Desktop` | Window, OpenAL audio, Windows and Linux MIDI |
| `DroneSynth.Tests` | Pitch, filter, LFO, effects, safety, storage and layout checks |
