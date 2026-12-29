#!/usr/bin/env bash
# Installs the debug wallet APK on a running Android emulator, starts it, and checks that it stays up and shows its
# screens without a crash: nationality, registration with its field errors, the waiting screen, the error page, and
# signed in with recorded answers the guided application, the menu's pages and Arabic. Run inside reactivecircus/android-emulator-runner
# (CI job android-emulator).
# Usage: scripts/android-emulator-smoke.sh <apk> <package> <output-dir>
set -euo pipefail
apk=$1 package=$2 out=$3
mkdir -p "$out"
adb wait-for-device
adb shell 'while [[ -z $(getprop sys.boot_completed) ]]; do sleep 2; done'
adb logcat -c
adb install -r "$apk"
# The runner turns animations off; the opening and the waiting screen are to be tested moving.
adb shell settings put global animator_duration_scale 1
adb shell monkey -p "$package" -c android.intent.category.LAUNCHER 1
sleep 25
adb exec-out screencap -p > "$out/first-screen.png"
adb logcat -d > "$out/logcat.txt"
# Kept while the walk runs, so that there is something to read when the emulator dies on the way.
adb logcat > "$out/logcat-walk.txt" &
logging=$!
(while sleep 5; do echo "$(date -u +%T) emulator $(ps -o rss=,pcpu= -p "$(pgrep -d, -f qemu-system)" | xargs) app $(timeout 5 adb shell "ps -o RSS,PCPU -p \$(pidof $package)" 2> /dev/null | tail -1 | xargs) free $(free -m | awk '/^Mem/ {print $7}')"; done) > "$out/load.txt" &
measuring=$!
walked=0
python3 "$(dirname "$0")/android-first-screens.py" "$out" "$package" || walked=$?
kill "$logging" "$measuring" 2> /dev/null || true
# When the emulator itself has died, adb waits for it until the job's limit.
if ! timeout 30 adb get-state > /dev/null; then
  echo "The emulator stopped during the walk. Load (KB, %), the last lines of the app and the emulator, the kernel:" >&2
  tail -15 "$out/load.txt" >&2
  tail -60 "$out/logcat-walk.txt" | cut -c1-240 >&2
  sudo dmesg | tail -8 >&2
  exit 1
fi
timeout 60 adb logcat -d > "$out/logcat.txt"
if ! adb shell pidof "$package" > /dev/null; then
  echo "The app is not running any more." >&2
  grep -n -A20 "FATAL EXCEPTION" "$out/logcat.txt" >&2 || true
  exit 1
fi
# Only a crash of the app counts: uiautomator, which reads the screen, can crash while it closes (29 December 2026).
if grep -q "AndroidRuntime: Process: $package," "$out/logcat.txt"; then
  grep -n -A20 "FATAL EXCEPTION" "$out/logcat.txt" >&2
  exit 1
fi
if [[ $walked -ne 0 ]]; then
  exit "$walked"
fi
echo "The app started and is running; screenshot in $out/first-screen.png"
