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
adb shell settings put global hide_error_dialogs 1 # the emulator's home screen sometimes hangs, and its warning would take our taps
adb shell monkey -p $app -c android.intent.category.LAUNCHER 1
sleep 25
infront() { adb shell dumpsys window | grep -q "mCurrentFocus=.*$app"; }
for _ in 1 2 3; do infront && break; adb shell monkey -p $app -c android.intent.category.LAUNCHER 1; sleep 8; done
infront || { echo "The app isn't in front"; exit 1; }
first=$(adb shell pidof $app)
shot() { adb exec-out screencap -p > check/$1.png; }
shot 1-drones
read -r w h < <(python3 -c "import struct;d=open('check/1-drones.png','rb').read(24);print(*struct.unpack('>II',d[16:24]))")
dp=$(adb shell wm density | grep -oE '[0-9]+' | tail -1)
echo "Screen $w x $h at $dp dpi"
tap() { adb shell input tap $1 $2; sleep 2; }
section() { tap $((w * (2 * $1 + 1) / 16)) $((h - 31 * dp / 160)); } # the eight buttons along the bottom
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
adb shell input tap $((w / 8)) $((h * 40 / 100)); answer 6b-type 440
# The same on an added drone, after holding the knob, which once closed the app
tap $((w / 2)) $((h * 255 / 1000)); shot 6c-more
tap $((w * 32 / 100)) $((h * 49 / 100)); shot 6d-eight
adb shell input swipe $((w / 6)) $((h * 54 / 100)) $((w / 6)) $((h * 54 / 100)) 1200; sleep 2
adb shell input tap $((w / 6)) $((h * 54 / 100)); answer 6e-ratio 1.5
for _ in 1 2; do tap $((w * 54 / 100)) $((h * 82 / 1000)); done # undo the ratio and the drones: what follows is about the usual load
tap $((w / 10)) $((h * 255 / 1000)); shot 6f-undone
[ "$first" = "$(adb shell pidof $app)" ] || { echo "The app closed"; exit 1; }
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 1; sleep 4; shot 7-sideways
adb shell settings put system user_rotation 0; sleep 3
adb shell input keyevent BACK; sleep 8                               # keeps playing in the background
adb shell dumpsys activity services $app > check/service.txt
adb shell monkey -p $app -c android.intent.category.LAUNCHER 1; sleep 5
shot 8-back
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
