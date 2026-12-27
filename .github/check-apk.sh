#!/usr/bin/env bash
# Installs the APK on the running emulator, uses it a little and fails if it isn't running at the end.
set -euo pipefail
app=io.github.doator27.dronesynth
mkdir -p check
trap 'adb logcat -d > check/logcat.txt' EXIT
adb install DroneSynth-android.apk
adb logcat -c
adb shell settings put secure immersive_mode_confirmations confirmed # hide Android's one-time full-screen tip
adb shell monkey -p $app -c android.intent.category.LAUNCHER 1
sleep 25
first=$(adb shell pidof $app)
adb exec-out screencap -p > check/1-panel.png
read -r w h < <(python3 -c "import struct;d=open('check/1-panel.png','rb').read(24);print(*struct.unpack('>II',d[16:24]))")
echo "Screen $w x $h"
# PAGE is at column 74 of 128 and PLAY at 82, on the last two of 29 rows
page() { adb shell input tap $((w * 74 / 128)) $((h * 28 / 29)); sleep 3; }
page; adb exec-out screencap -p > check/2-extras.png
page; adb shell input tap $((w * 102 / 128)) $((h * 5 / 58)); sleep 2 # NEW BEAT also starts it
adb exec-out screencap -p > check/3-drums.png
page; adb exec-out screencap -p > check/4-lines.png
page; adb shell input tap $((w * 69 / 128)) $((h * 35 / 58)); sleep 2 # GRAB
adb exec-out screencap -p > check/5-studio.png
adb shell input keyevent BACK; sleep 8                     # keeps playing in the background
adb shell dumpsys activity services $app > check/service.txt
adb shell monkey -p $app -c android.intent.category.LAUNCHER 1; sleep 5
adb exec-out screencap -p > check/6-back.png
last=$(adb shell pidof $app)
echo "Process $first then $last"
[ -n "$first" ] && [ "$first" = "$last" ]
grep -q 'isForeground=true' check/service.txt
