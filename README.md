# Drone Synth

A software drone synthesizer modelled on the controls and ranges of the Stylophone CPM DS-2, with drums, synth lines,
a piano roll, a mixer and endless music. Written in C#. Runs on Windows, Linux and Android with the same interface and
features. On a computer there is also a classic DOS text-mode front panel, made with [SadConsole](https://sadconsole.com/).

This is an independent project, not affiliated with or endorsed by Dubreq/Stylophone.

## Download

Windows, Linux and Android builds are on the repository's Releases page. None needs .NET installed.

- **Windows:** unzip everything and run `DroneSynth.exe`. It isn't signed, so SmartScreen may ask: More info > Run anyway.
- **Linux:** unpack and run `./DroneSynth`.
- **Android 10 or newer:** open the APK on the phone and allow installing from that source. Later versions are offered
  inside the app: it asks GitHub once a day (More > Check daily turns that off) and installs over the old one.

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

`--classic` or `--modern` picks the look for one run, `--compact --touch` gives the classic panel for small touch screens, and
`--software` draws the modern look without the graphics card.

The Android app is built separately, with the .NET 10 SDK, `dotnet workload install android` and the Android SDK:

```bash
cd src/DroneSynth.Android && dotnet build -c Release
```

## Releases

On GitHub: Actions > Build > Run workflow. Leave the version empty for the next number, or type one such as `0.2.0`.
Everything is tested and built, then released with all three downloads (`.github/workflows/release.yml`). Pushing a tag
such as `v0.2.0` does the same.

Android only installs an update signed with the same key as the installed app. The key lives in two repository secrets
(Settings > Secrets and variables > Actions), `ANDROID_KEYSTORE_BASE64` and `ANDROID_KEYSTORE_PASSWORD`. Without them each
APK gets a one-time key and can't update an installed one. To make a key:

```bash
source .github/make-key.sh ~/dronesynth-key
echo "$KEYSTORE"            # ANDROID_KEYSTORE_BASE64
echo "$KEYSTORE_PASSWORD"   # ANDROID_KEYSTORE_PASSWORD
```

Keep both values somewhere safe and private: without them no installed copy can ever be updated again.

The app can only see releases while the repository is public.

## Controls

**Themes** (three dots > Themes) changes the colours of the whole app: Midnight, Black, Synthwave, Terminal, Ember, Ocean, Forest, Arctic, Contrast,
Daylight, Paper and Candy, and six psychedelic ones whose background moves slowly: Liquid Light, Acid, Mushroom, Kaleidoscope, Blacklight and Tie-dye.
A switch at the bottom of the same window makes it stand still. The choice is remembered. The classic panel keeps its own look.

### On a computer

The same pages as on the phone, down the left side; everything under [On a phone](#on-a-phone) works here with the mouse. F1 lists all keys.

- **Mouse:** drag a knob, or turn it with the wheel (Shift = fine). Click it once to type a value. Double-click resets it; right-click opens fine control and MIDI linking. In the piano roll,
  right-click removes a note, the wheel moves up and down and Shift+wheel sideways. Drop sound files, folders or ZIP packs on the window to add them to your samples.
- **Keyboard:** Z-M and Q-P play notes, `[` `]` change octave, Space plays and stops. Ctrl+1-8 go to a page, Tab to the next tab. Arrows choose a control, +/- and
  PgUp/PgDn turn it, Enter presses it, Del resets it. Ctrl+Z undo, Ctrl+S save, F10 visualizer, F11 full screen, Ctrl and +/- make everything larger or smaller.
- **Classic panel:** three dots > Classic panel, or Ctrl+L. Ctrl+L goes back. The sound stops for a moment while it changes. It has the DS-2 panel, drums, lines,
  sampler and song; the newer features are only in the modern look.

### Classic panel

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
| Ctrl+L | The modern look |

### On a phone

Works upright or sideways. Eight pages along the bottom: Drones, Motion (LFO, steps, cables, evolve), Beat (drums, samples,
clock), Lines, Roll, Song, Play and Mix.

- Drag a knob up or down; move slowly for fine changes. Tap it once to type a value (440, 1.2k, 250 ms, or 3/2 for a ratio). Double-tap resets it. Hold it for help, fine buttons and MIDI linking.
- **Key** (on Lines, Play, Motion > Evolve): choose a home note and one of 40 scales from around the world. While **In key** is on, everything
  you play, write or make at random stays in it, and the Play page shows pads with only the key's notes. Tap it for **Any note**; the key is
  remembered. Arab, Iranian, gamelan and Thai scales use their own in-between tuning (gamelan tunings differ from place to place; these are typical).
- **Random** on Lines makes a new bass, lead or chords that fits what is there: it follows the same chords, the bass lands
  with the kick, and the lead repeats a short idea. **Random all** redoes the three together with new chords. The button beside Random chooses a **style**: a walking
  bass, held root, octaves or funk; a riff, arpeggio or long notes; held, offbeat or stuttering chords. Beats have styles too, from rock to bossa nova. With **Any note**,
  some passing notes step outside the key. Motion > Steps has the same for the drones.
- **Blank slate** (Presets, or the three dots): starts over with one steady tone in the wave you choose, 220 Hz, with nothing else running: no effects, LFO
  movement, cables, beat or second drone. Build it up from there: drone II waits at the same pitch and wave with its volume down. Undo brings the old sound back.
- **Standing wave** (one of the visualizers; tap the display, then Previous or Next): listens for the shortest time after which the whole sound repeats, down to 2 Hz. If there is one, it shows
  the wave moving on a string between fixed ends, with dots where it never moves. If not, it says how near the sound comes, and **Tune the drones to one**
  moves drone II to the nearest pitch that shares one. LFOs on pitch keep it from holding still.
- **LFO speed** (Motion > LFO): **Same** runs both LFOs in step at one speed, **Free** gives LFO II its own over the same 0.02-70 Hz, and **Ratio** runs
  LFO II a number of times as fast as LFO I: pick a common one, turn the knob, or tap Type for any from 1/16 to 16, such as 1.5 or 3/2. It follows when LFO I's
  speed changes. Choosing Ratio gives Drone I to LFO I and Drone II to LFO II. The LFO speed and restart cables move both. On the panel these are LFO SYNC and
  RATE II; the ratio's number is set in the modern look.
- **Note lengths** on Lines: drag a note sideways to stretch it, from a 64th up to a whole bar, or use − and + at the top right. A stretched note
  holds its level and then ends; **Fade** lets it die away by Decay as before. Drag up or down for the pitch.
- **1/16, 1/32, 1/64** sets the grid of the note page and of recording. On the finer ones the numbers beside it choose which part of the bar you
  see. Recording keeps how long you held each key. The arpeggio goes to 1/64 too.
- Drum steps: tap for hit, loud, maybe, off; swipe to paint; hold for a roll of two, then four 64ths.
  **1/16, 1/32, 1/64** above the squares makes each one shorter; the buttons beside it choose which part of the bar you see. Notes: tap to add, drag up or down for pitch, hold to remove.
- **Roll** is a piano roll for drums, bass, lead and chords, one part at a time with the others faint behind. Tap an empty place to add, tap a
  note to choose it and again to remove it, drag it to move, drag its end to stretch. Drag an empty place, or the strip on top, to look around.
  While playing it shows every part; tap one to change it. Up to four notes of a line can start together; they also end together. On the lead, notes that start at different times can overlap.
- **Length** (Roll and Beat): a pattern can be 1 to 256 bars long. − and + change it by a bar; tap the number to type it. New bars carry on what is
  there. **Drop in > New bar** adds a clip after the end. In a song, give a slot as many bars as its pattern.
- **Songs of any length** (Song): fill the sixteen slots and another page of them appears, up to 999 slots. A slot lasts 1 to 256 bars (**Other** to
  type it). **Double** puts a copy after a slot, **Delete** closes the gap, **Play here** starts from it.
- **Triplets**: tap a note or a drum step, then **Triplet** (Lines, Beat or Roll) and a kind, from three in a bar (1/2) to three in a quarter of a beat (1/32).
  On a line they can stay on one note or run up, down or along the chord. Each of the three is a note of its own: change, silence or remove any of them.
  They stay even when swing is on. On Windows and Linux with `--classic` they play but can't be placed.
- **Pedal** is the hi-hat played with the foot. It closes the open hat, like the closed hat does, and MIDI note 44 plays it.
- **Hold play** on Beat, Lines, Roll or Song to start from the bar or slot on screen.
- **Time signatures**: tap the 4/4 beside a drum's name (Beat), above the notes (Lines) or on the Roll, or see them all under Beat > Clock. **Whole drum kit** and
  **Everything** change them together. Each drum, sample and line can also have its own, from 2/4 to 15/16, and then goes round at its own length against the others at the same tempo. It is the same
  in all four patterns, and every instrument starts from its first beat when another pattern comes on. A pattern of up to four bars holds at most three bars of 5/4,
  two of 6/4, 7/4, 11/8 or 12/8; a longer one holds as many as it has bars. In the classic panel they play but can't be changed.
  **Your own**: three dots > **Time signatures**, or **+ Own** where you choose one. Set the upper number (tap it to type) and /2, /4, /8 or /16, up to 16/4, then save.
  Up to ten are kept and offered with the others.
- **Endless** (Song > Endless) is ambient music that makes itself up in the key you choose, or one it picks. Phrases of different lengths go round
  against each other and change a note at a time, chords wander and come home, sounds melt into others, and instruments fade in and out. **Pace** is how soon it moves
  on, **Notes** how many it plays; **Wander** lets it visit other keys, **Keep** leaves your sounds alone, **Something new** changes it all at the next bar.
  It plays over your sound without changing your knobs or patterns, follows the mixer and what you have switched off, and goes on with the screen off.
  You can load other presets, play along and record meanwhile. Stop ends it. It can only be started on a phone.
- **Any wave, anywhere**: tap Wave on a drone or line (the button shows the wave's name once you've chosen one), or on an LFO, and draw one cycle with a finger, or pick
  one of 18 shapes. All shapes and your eight drawings work on both drones, bass, lead, chords and both LFOs. Drawings are saved in presets. (The classic panel plays them but can't draw them.)
- **Genre** (Song > Endless) picks the kind of music, 53 in all. Ambient is the slow, drifting music from before. Western: Rock, Blues, Jazz, Country,
  Funk, Hip-hop, Classical, House, Techno, Trance, Drum & bass, Gabber, Synthwave, Metal, Punk, Soul, Disco, Gospel, Bluegrass, Ska, Ragtime, Dubstep,
  Lo-fi, UK garage and Minimalism. Around the world: Reggae, Dub, Irish jig and reel, Gamelan, Hindustani, Flamenco, Arabic, Klezmer, Bossa nova, Salsa,
  Afrobeat, Kora, Ethio-jazz, Japanese, Tango, Samba, Cumbia, Reggaeton, Balkan, Polka, Persian, Carnatic, Bhangra, Chinese, Highlife and Amapiano.
  Each has its own rhythm, bass, bar length, tempo, scales and instruments, played by the synth, so they are impressions rather than the real thing.
  Once you pick one, its **styles** are listed: slow blues, boogie or minor blues, for instance. A mood can be added to any of them.
  Each genre follows its own rules of form. A blues has twelve bars and a line, the same line again and an answer, with blue notes when any key is
  allowed. Jazz plays a 32-bar theme and solos over it with a walking bass. Irish tunes repeat both parts and move on after three times round. A raga
  opens with a slow alap before the tabla enters, and keeps to its own notes on the way up. Gamelan instruments weave around one core melody between
  gongs. House, trance and the like break down, build and drop. The page shows which part is playing. In a key you chose, every note stays in it.
- **Mood** (Song > Endless) gives endless music a direction: Happy, Sad, Upbeat, Triumphant, Melancholy, Focused, Calm, Dreamy,
  Mysterious, Romantic, Hopeful, Playful, Angry, Tense, Epic, Nostalgic, Lonely, Hypnotic or Sleepy. Each has its own
  chord progressions, rhythms, melodies, sounds and speed, and sets Pace, Notes, Drums and Tempo to suit, which you can then change. A key you chose stays;
  with any key allowed the mood also picks the scale. Your own tempo comes back when endless music stops.
- **Visualizers** (tap the picture at the top, or More > Visualizer): Wave, Spectrum, Orbit, Classic, Ridges, Stars, Fire, Tunnel, Kaleidoscope, Aurora and Light rig (a concert rig with moving trusses,
  after the one Chris Kuroda, CK5, runs for Phish), and Circles: one circle for each instrument that is playing, all round the same centre and bent into that instrument's own wave,
  with the drums inside, then samples and lines, and the drones outermost.
  Tap for the next one, or let them take turns every 25 seconds.
- **With the screen off** the phone moves apps to slow processor cores, so the app then makes the sound over a second ahead. If it still stutters, choose
  More > Play with screen off, which asks Android's battery saver to leave the app alone. The last line of More shows how busy the phone is and counts gaps in the sound.
- **Drop in** (Roll): ready-made beats, fills, basslines, melodies and chords in your key, at the bar you choose; **Repeat** fills the rest of the
  pattern. **Select**, drag, then **Save** keeps your own piece under **Mine**, for every preset.
- **Kits** and **Sounds** (Beat, Lines, Drones) are ready-made sounds for all drums, one drum, a line or one drone. **Random** beside a drum's name
  changes that drum only.
- **Headphone sync** (three dots): Bluetooth headphones play everything a little late. The playheads, pictures and recorded notes wait for them, by what
  Android says about the delay. If the dot there doesn't flash with the beat, Earlier and Later put it right. Keys you tap still sound late; for playing live
  use the speaker or a cable.
- **MIDI keyboards** (three dots): USB ones connect by themselves; Bluetooth ones are found and connected there. How hard you play counts, the
  sustain pedal holds notes on the synth lines, and pads on MIDI channel 10 always play the drums. Play > Drums gives a pad for each on screen.
- Cables: drag from a source to a control, then set its strength below.
- The name at the top opens presets. The three dots have recording, live input, the full-screen display and updates.
- The drones keep playing with the screen off; mute them from the notification. Recordings go to Music/DroneSynth.

The drones never stop: notes only move their pitch, and middle C leaves the PITCH knobs as set.
VOLUME is what you hear; MAIN OUT also sets the recorded level.

## Groove section

The GROOVE tab adds a rhythm section around the drones. NEW BEAT and NEW LINES make a starting point.

- **Drum machine:** kick, snare, rim, clap, three toms, hat, open hat, ride, crash and bell, all synthesized. Click a step for hit, accent, maybe
  (plays about half the time) and off; drag along a row to paint; right-click or hold to clear. Click a name to silence it.
- **Synth lines:** bass, lead and chords. Drag a step for its note and click it for on/off. Below the note are ACC (accent) and
  SLD (slide). CHORD adds notes above each step. Scale lock keeps every line in the scale.
- **Clock:** tempo, swing, bar length, and four patterns (A to D) that can loop in turn. A pattern change waits for the next bar.
- **With the drones:** PUMP lets the kick duck them, DRN SEQ moves their step sequencer with the beat, and the CLOCK, KICK and
  BASS jacks patch into their inputs. BASS follows the bass line's pitch, 1 volt per octave from C2.

Patterns made on a phone can be four bars long with hits on 64ths. They play here too, but only the first bar's sixteenths are shown and edited.

Patterns are saved in presets and sessions. NIGHT TRAIN, DUB TEMPLE, GLASS CLOCK and BROKEN MACHINE show it off.

## Mixer (phone)

The **Mix** button on a phone has three pages. Each preset remembers its own groups and mix; Windows and Linux play them but can't edit them.

- **Faders**: up to six groups, each with a level, a meter, mute and solo. Double-tap a fader for 0 dB. Tap a group's name to open its effects.
- **Effects**: pan, random pan (every hit or note lands somewhere new; drones wander), a filter sweep (left takes away highs, right takes away lows), delay and reverb amounts, drive, and pump (ducks the group on each kick, except the kick itself). One tempo-synced delay and one reverb are shared by every group. The drones also keep their own delay and reverb from the Drones pages.
- **Groups**: tap an instrument to move it to the chosen group: any drum, sample, bass, lead, chords or either drone. Drag sideways to set its own level. Groups can be renamed. The live input goes with Drone I.

### Your own sounds

**My samples** (three dots, or "Sounds" beside any instrument) keeps sounds you record or buy.

- **Import** takes a whole pack as it is sold, in its ZIP file, or single files: WAV and AIFF everywhere, and on Android also MP3, M4A, FLAC and OGG. Files can also be shared to the app
  from another one. RAR files must be unpacked first, and packs made only for Kontakt or another program can't be read. The first 30 seconds of a file are used.
- **Use:** choose the instrument with the arrows at the top, then tap a sound. Every drum, sampler row, line and drone can play one; "Built-in" goes back to its own sound.
  Lines and drones follow the notes you play, using the note the sample was recorded at: read from the file or its name, or found by listening, and changeable in the editor.
- **Kits:** "Make a kit" in a pack puts its sounds on the drums by their names. Change any drum you like, then Beat > Kits > Save this kit. Your kits are listed first there.
- **Record** takes up to 30 seconds from the microphone.
- **Edit:** drag the two handles to mark a part. Trim, Cut silence, Louder, Reverse, Fade in and out, Loop (keeps a held note sounding), and the recorded note. Save changes the sound
  everywhere it is used; Save new keeps the original.

Presets and kits remember samples by name, so keep the samples they use.

**Drones on and off:** the On button on a drone's page, or both on Drones > Main.

## Studio page

- **Sampler:** four sample rows, stepped like the drums. GRAB samples the last bar you heard (the last four seconds when the
  groove is stopped) into the selected row. LOAD picks from the `samples` folder beside your presets, where you can put your own
  WAV files (first 30 seconds used). Presets remember samples by file name, so keep the files.
- **Song:** 16 slots (more in the modern look), each with a pattern, a number of bars and what is heard: everything, drums, lines, or only the drones.
  Set LOOP to SONG to play it; SONG END loops or stops.
- **Playing live:** KEYS chooses what the keyboard, letter keys and MIDI control: the drones, or the bass, lead or chord line,
  or the drums.
  Several keys on the lead sound together, up to eight, and those on the chord line make your own chord (four). **Poly** on the Lead page switches
  the lead to one note at a time. HOLD keeps keys down until you play them again. REC writes what you play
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
| `DroneSynth.UI` | Classic panel, input and displays. Uses SadConsole only, no desktop code |
| `DroneSynth.Desktop` | Windows for both looks, OpenAL audio, Windows and Linux MIDI |
| `DroneSynth.Phone` | The phone interface, drawn with SkiaSharp, and the update check |
| `DroneSynth.Android` | Android app: hosts the phone interface, background playback, MIDI, installing updates |
| `DroneSynth.Tests` | Pitch, filter, LFO, effects, safety, storage and layout checks |
