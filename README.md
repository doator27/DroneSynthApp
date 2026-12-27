# Drone Synth

A software drone synthesizer with a DOS text-mode front panel, modelled on the controls and ranges of the
Stylophone CPM DS-2. Written in C# with [SadConsole](https://sadconsole.com/). Runs on Windows, Linux
and Android.

This is an independent project, not affiliated with or endorsed by Dubreq/Stylophone.

## Download

Windows, Linux and Android builds are on the repository's Releases page. None needs .NET installed.

- **Windows:** unzip everything and run `DroneSynth.exe`. It isn't signed, so SmartScreen may ask: More info > Run anyway.
- **Linux:** unpack and run `./DroneSynth`.
- **Android 10 or newer:** open the APK on the phone and allow installing from that source.

## Run from source

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet run -c Release --project src/DroneSynth.Desktop
dotnet test -c Release
```

Build a copy that needs no .NET install (use `linux-x64` for Linux). Keep the files in `publish` together:

```bash
dotnet publish src/DroneSynth.Desktop -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -o publish
```

Presets, recordings and settings are kept in `%APPDATA%\DroneSynth` (Windows) or `~/.config/DroneSynth` (Linux).
Start with `--data <folder>` to use another place.

`--compact --touch` shows the phone version on a computer.

The Android app is built separately, with the .NET 10 SDK, `dotnet workload install android` and the Android SDK:

```bash
cd src/DroneSynth.Android && dotnet build -c Release
```

## Releases

On GitHub: Actions > Build > Run workflow, type a version such as `0.2.0` and run it. Pushing a tag such as `v0.2.0`, or publishing a release with a new tag on GitHub, tests, builds and adds all three downloads (`.github/workflows/release.yml`).

Android only installs an update signed with the same key as the installed app. Until the repository has the secrets
`ANDROID_KEYSTORE_BASE64` and `ANDROID_KEYSTORE_PASSWORD`, each APK gets a one-time key, and you must uninstall the
old version first, which deletes its presets. To make a key (keep the file and password safe):

```bash
keytool -genkeypair -keystore dronesynth.keystore -alias dronesynth -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Drone Synth"
base64 -w0 dronesynth.keystore   # this text is ANDROID_KEYSTORE_BASE64
```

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
| G, Space | Next page; play and stop |
| Arrows, Tab, 1-9 | Select a control or section |
| W/S, +/-, PgUp/PgDn | Adjust (Shift fine, Ctrl coarse) |
| Home, End, Del | Minimum, maximum, default |
| Enter | Use a switch, button or jack |
| F1-F12 | Help, presets, save, random, record, play keys, MIDI learn, cables, live input, display, full screen, mute |
| F6, then Z-M and Q-P | Play notes; `[` `]` change octave |
| Ctrl+Z, Ctrl+S, Ctrl+Q | Undo, save preset, quit |

On Android, drag knobs, tap switches, drag between jacks, and hold a jack to unplug it. PAGE switches between the front
panel and the extras. The drones keep playing with the screen off; mute them from the notification.
Recordings go to Music/DroneSynth.

The drones never stop: notes only move their pitch, and middle C leaves the PITCH knobs as set.
VOLUME is what you hear; MAIN OUT also sets the recorded level.

## Groove section

The GROOVE tab (DRUMS and LINES on phones) adds a rhythm section around the drones. NEW BEAT and NEW LINES make a starting point.

- **Drum machine:** kick, snare, clap, hat, open hat, tom, rim and bell, all synthesized. Click a step for hit, accent, maybe
  (plays about half the time) and off; drag along a row to paint; right-click or hold to clear. Click a name to silence it.
- **Synth lines:** bass, lead and chords. Drag a step for its note and click it for on/off. Below the note are ACC (accent) and
  SLD (slide). CHORD adds notes above each step. Scale lock keeps every line in the scale.
- **Clock:** tempo, swing, bar length, and four patterns (A to D) that can loop in turn. A pattern change waits for the next bar.
- **With the drones:** PUMP lets the kick duck them, DRN SEQ moves their step sequencer with the beat, and the CLOCK, KICK and
  BASS jacks patch into their inputs. BASS follows the bass line's pitch, 1 volt per octave from C2.

Patterns are saved in presets and sessions. NIGHT TRAIN, DUB TEMPLE, GLASS CLOCK and BROKEN MACHINE show it off.

## Studio page

- **Sampler:** four sample rows, stepped like the drums. GRAB samples the last bar you heard (the last four seconds when the
  groove is stopped) into the selected row. LOAD picks from the `samples` folder beside your presets, where you can put your own
  WAV files (first 30 seconds used). Presets remember samples by file name, so keep the files.
- **Song:** 16 slots, each with a pattern, a number of bars and what is heard: everything, drums, lines, or only the drones.
  Set LOOP to SONG to play it; SONG END loops or stops.
- **Playing live:** KEYS chooses what the keyboard, letter keys and MIDI control: the drones, or the bass, lead or chord line.
  Several keys on the chord line make your own chord. HOLD keeps keys down until you play them again. REC writes what you play
  into the playing pattern, on the nearest step.
- **Arpeggiator:** plays held keys, or that line's own steps, one note at a time: up, down, both ways or random.

## What follows the hardware, and what doesn't

From the DS-2 manual: every knob, switch and jack; pitch 27 Hz-1.6 kHz, cutoff 15 Hz-12 kHz, LFO 0.02-70 Hz, delay
70-450 ms, reverb decay 0.5-2 s; 12 dB/oct filters; 1 V/oct pitch; jack voltages; the 14 LFO waves and 8 reverbs.

The manual doesn't give these, so they are estimates (some read from its icons): the exact LFO wave curves, how far
each LFO DEPTH knob reaches, the CV scaling of RATE, PWM and CUTOFF, how the X-WAVE blend is levelled, and the reverb
algorithms' internals. They have not been compared with a real unit.

Added in software: the groove section, sampler, song mode, arpeggiator, a step sequencer, scale lock, morphing between presets, RANDOM and DRIFT jacks, a sleep timer, presets, WAV recording, random patches, undo, EVOLVE (slow automatic movement), glide, note input,
MIDI with learn, clean/analog sound, live input to AUX IN, cable levels, and the displays.

## Code

| Project | |
|---|---|
| `DroneSynth.Core` | Sound engine, patches, presets, recorder. No dependencies |
| `DroneSynth.UI` | Panel, input and displays. Uses SadConsole only, no desktop code |
| `DroneSynth.Desktop` | Window, OpenAL audio, Windows and Linux MIDI |
| `DroneSynth.Android` | Android app: touch, background playback, MIDI |
| `DroneSynth.Tests` | Pitch, filter, LFO, effects, safety, storage and layout checks |
