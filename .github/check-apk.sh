#!/usr/bin/env bash
# Installs the APK on the running emulator, uses it a little and fails if it isn't running at the end.
set -euo pipefail
app=io.github.doator27.dronesynth
mkdir -p check
trap 'adb logcat -d > check/logcat.txt' EXIT
adb install DroneSynth-android.apk
adb logcat -c
adb shell monkey -p $app -c android.intent.category.LAUNCHER 1
sleep 25
first=$(adb shell pidof $app)
adb exec-out screencap -p > check/1-panel.png
read -r w h < <(python3 -c "import struct;d=open('check/1-panel.png','rb').read(24);print(*struct.unpack('>II',d[16:24]))")
echo "Screen $w x $h"
# PAGE is at column 82 of 128, on the last two of 29 rows
adb shell input tap $((w * 82 / 128)) $((h * 28 / 29)); sleep 3
adb exec-out screencap -p > check/2-extras.png
adb shell input keyevent BACK; sleep 8                     # keeps playing in the background
adb shell dumpsys activity services $app > check/service.txt
adb shell monkey -p $app -c android.intent.category.LAUNCHER 1; sleep 5
adb exec-out screencap -p > check/3-back.png
last=$(adb shell pidof $app)
echo "Process $first then $last"
[ -n "$first" ] && [ "$first" = "$last" ]
grep -q 'isForeground=true' check/service.txt
