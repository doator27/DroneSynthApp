#!/usr/bin/env bash
# Installs the APK on the running emulator, uses it a little and fails if it isn't running at the end.
set -euo pipefail
app=io.github.doator27.dronesynth
mkdir -p check
report() {
  code=$?
  adb logcat -d > check/logcat.txt
  if [ $code != 0 ]; then
    echo "--- Why it stopped"
    grep -E 'AndroidRuntime|F DEBUG|F libc|MonoDroid|mono-rt|DOTNET|monodroid|Process .*dronesynth.*died' check/logcat.txt | cut -c1-300 | tail -80 || true
  fi
}
trap report EXIT
adb install DroneSynth-android.apk
adb logcat -c
adb shell settings put secure immersive_mode_confirmations confirmed # hide Android's one-time full-screen tip
sleep 25 # a phone that has just started is busy with itself
adb shell monkey -p $app -c android.intent.category.LAUNCHER 1
sleep 25
# Read to the end first: grep -q stops early, which counts as a failure of the whole line here
focus() { adb shell dumpsys window | grep 'mCurrentFocus' | tail -1 || true; }
# The emulator's own home screen sometimes hangs, and Android's warning about it takes every tap. One about this app is a failure.
calm() {
  local f x y
  for _ in 1 2 3; do
    f=$(focus)
    [[ $f == *"Not Responding"* ]] || return 0
    if [[ $f == *$app* ]]; then echo "The app isn't responding"; exit 1; fi
    echo "Closing a warning: $f"
    adb shell uiautomator dump /sdcard/warning.xml >/dev/null || true
    adb shell cat /sdcard/warning.xml > check/warning.xml || true
    read -r x y < <(python3 -c "
import re
m = re.search(r'text=\"Close app\"[^>]*bounds=\"\[(\d+),(\d+)\]\[(\d+),(\d+)\]\"', open('check/warning.xml').read())
a = [int(n) for n in m.groups()] if m else [0, 0, 540, 2438]
print((a[0] + a[2]) // 2, (a[1] + a[3]) // 2)") || true
    adb shell input tap $x $y; sleep 3
  done
}
infront() { calm; where=$(focus); [[ $where == *$app* ]]; }
for _ in 1 2 3 4; do infront && break; adb shell monkey -p $app -c android.intent.category.LAUNCHER 1; sleep 8; done
infront || { echo "The app isn't in front: $where"; adb exec-out screencap -p > check/0-front.png; exit 1; }
first=$(adb shell pidof $app)
shot() { adb exec-out screencap -p > check/$1.png; }
shot 1-drones
read -r w h < <(python3 -c "import struct;d=open('check/1-drones.png','rb').read(24);print(*struct.unpack('>II',d[16:24]))")
dp=$(adb shell wm density | grep -oE '[0-9]+' | tail -1)
echo "Screen $w x $h at $dp dpi"
tap() { adb shell input tap $1 $2; sleep 2; }
section() { calm; tap $((w * (2 * $1 + 1) / 16)) $((h - 31 * dp / 160)); } # the eight buttons along the bottom
section 1; shot 2-motion
section 2; tap $((w * 53 / 100)) $((h * 295 / 1000)); shot 3-beat      # RANDOM makes a beat and starts it
section 3; shot 4-lines
section 4; shot 4b-roll
section 6; adb shell input swipe $((w / 8)) $((h * 80 / 100)) $((w * 7 / 8)) $((h * 80 / 100)) 1500; shot 5-play
section 7; adb shell input swipe $((w / 10)) $((h * 45 / 100)) $((w / 10)) $((h * 60 / 100)) 600; shot 5b-mix # turns a group down
section 0; adb shell input swipe $((w / 8)) $((h * 34 / 100)) $((w / 8)) $((h * 25 / 100)) 600; shot 6-knob
# One tap on a knob asks for its value in a window of Android's own
answer() { # name of the picture, text to type
  sleep 4; shot $1
  adb shell uiautomator dump /sdcard/window.xml; adb shell cat /sdcard/window.xml > check/window.xml
  grep -q 'EditText' check/window.xml || { echo "Tapping a knob doesn't ask for a value ($1)"; exit 1; }
  adb shell input text $2
  python3 - > check/set.txt <<'PY'
import re
s = open('check/window.xml').read()
a = [int(n) for n in re.search(r'text="set"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"', s, re.I).groups()]
print((a[0] + a[2]) // 2, (a[1] + a[3]) // 2)
PY
  read -r x y < check/set.txt
  tap $x $y; shot $1-done
}
calm; adb shell input tap $((w / 8)) $((h * 40 / 100)); answer 6b-type 440
# Holding one opens fine control, where tapping the number asks too
calm
adb shell input swipe $((w / 8)) $((h * 40 / 100)) $((w / 8)) $((h * 40 / 100)) 1200; sleep 3; shot 6c-fine
adb shell input keyevent BACK; sleep 2
adb shell input tap $((w * 3 / 8)) $((h * 74 / 100)); answer 6d-resonance 25
[ "$first" = "$(adb shell pidof $app)" ] || { echo "The app closed"; exit 1; }
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 1; sleep 4; shot 7-sideways
adb shell settings put system user_rotation 0; sleep 3
adb shell input keyevent BACK; sleep 8                               # keeps playing in the background
adb shell dumpsys activity services $app > check/service.txt
adb shell monkey -p $app -c android.intent.category.LAUNCHER 1; sleep 5
shot 8-back
# Samples: a pack through Android's file window, and an MP3 shared to the app
python3 - <<'PY'
import io, math, struct, wave, zipfile
def tone(hz):
    f = io.BytesIO()
    with wave.open(f, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(44100)
        w.writeframes(b''.join(struct.pack('<h', int(20000 * math.exp(-i / 4000) * math.sin(i * hz * 6.283 / 44100))) for i in range(22050)))
    return f.getvalue()
with zipfile.ZipFile('check/checkpack.zip', 'w') as z:
    for name, hz in (('Kick 1', 60), ('Snare 1', 200), ('Closed Hat', 900)): z.writestr(f'Pack/{name}.wav', tone(hz))
PY
adb push check/checkpack.zip /sdcard/Download/checkpack.zip
adb push .github/check-tone.mp3 /data/local/tmp/Shared.mp3; adb shell chmod 644 /data/local/tmp/Shared.mp3
samples() { # what the log must say
  for _ in 1 2 3 4 5 6 7 8 9 10; do
    adb logcat -d -s DroneSynth:I > check/samples.txt
    grep -q "Samples: $1" check/samples.txt && return 0
    sleep 2
  done
  echo "Samples weren't added, wanted $1:"; cat check/samples.txt; shot 8z-samples; exit 1
}
section 2; tap $((w / 2)) $((h * 252 / 1000)); shot 8b-samples            # the Samples tab, to be looked at
tap $((w * 93 / 100)) $((h * 85 / 1000)); shot 8c-more
tap $((w * 27 / 100)) $((h - 38 * dp / 160)); sleep 2; shot 8d-mysamples  # the last item, My samples
tap $((w * 27 / 100)) $((h - 35 * dp / 160)); sleep 6; shot 8e-files       # Import
found=
for _ in 1 2 3 4; do
  adb shell uiautomator dump /sdcard/files.xml >/dev/null || true; adb shell cat /sdcard/files.xml > check/files.xml || true
  read -r x y found < <(python3 -c "
import re
m = re.search(r'text=\"checkpack[^\"]*\"[^>]*bounds=\"\[(\d+),(\d+)\]\[(\d+),(\d+)\]\"', open('check/files.xml').read())
a = [int(n) for n in m.groups()] if m else None
print(*(((a[0] + a[2]) // 2, (a[1] + a[3]) // 2, 'yes') if a else (0, 0, '')))") || true
  [ -n "$found" ] && break; sleep 3
done
[ -n "$found" ] || { echo "The pack isn't shown in the file window"; shot 8z-files; exit 1; }
adb shell input tap $x $y; samples "0 loose, 3 in packs"; sleep 2; shot 8f-pack
activity=$(adb shell cmd package resolve-activity --brief $app | tail -1 | tr -d '\r')
adb shell am start -a android.intent.action.SEND -t audio/mpeg --eu android.intent.extra.STREAM file:///data/local/tmp/Shared.mp3 -n $activity
samples "1 loose, 3 in packs"; sleep 2; shot 8g-shared
adb shell input keyevent BACK; sleep 2; infront || adb shell monkey -p $app -c android.intent.category.LAUNCHER 1; sleep 3; shot 8h-after
# Endless music with the screen off: it must work ahead and never run dry
section 5; tap $((w * 3 / 4)) $((h * 250 / 1000)); shot 9-endless
tap $((w / 2)) $((h * 523 / 1000)); sleep 5; shot 9b-endless
adb shell input keyevent SLEEP; sleep 50
adb logcat -d -s DroneSynth:I | tee check/sound.txt | tail -12
adb shell input keyevent WAKEUP; adb shell wm dismiss-keyguard; sleep 4; shot 9c-awake
# A gap or two as the screen goes off can be the emulator, which draws in software; once it works ahead there must be none.
background=$(grep 'Ahead' check/sound.txt | grep -oE 'In the background: .*' | sed -E 's/no gaps/0 gaps/; s/.*, ([0-9]+) gaps?.*/\1/')
early=$(sed -n 2p <<< "$background"); late=$(tail -1 <<< "$background")
echo "Gaps with the screen off: ${early:-?} at first, ${late:-?} in the end"
[ -n "$early" ] && [ "$early" = "$late" ] && [ "$late" -le 3 ] || { echo "The sound had gaps, or never worked ahead"; exit 1; }
adb shell input keyevent HOME; sleep 3; adb shell monkey -p $app -c android.intent.category.LAUNCHER 1; sleep 4 # and once more
last=$(adb shell pidof $app)
echo "Process $first then $last"
[ -n "$first" ] && [ "$first" = "$last" ]
grep -q 'isForeground=true' check/service.txt
