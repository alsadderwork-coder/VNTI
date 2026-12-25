#!/usr/bin/env bash
# Installs the debug wallet APK on a running Android emulator, starts it, and checks that it stays up and shows its
# screens without a crash: nationality, registration with its field errors, the waiting screen, the error page, and
# signed in with recorded answers the guided application, the menu's pages and Arabic. Run inside reactivecircus/android-emulator-runner
# (CI job android-emulator).
# Usage: scripts/android-emulator-smoke.sh <apk> <package> <output-dir>
set -euo pipefail
apk=$1 package=$2 out=$3
mkdir -p "$out"
"${ANDROID_HOME:?}/emulator/emulator" -help-gpu || true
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
emulator=$(pgrep -d, -f qemu-system)
(
  silent=0
  while sleep 5; do
    app=$(timeout 5 adb shell "ps -o RSS,PCPU -p \$(pidof $package)" 2> /dev/null | tail -1 | xargs) || true
    echo "$(date -u +%T) emulator $(ps -o rss=,pcpu= -p "$emulator" | xargs) app $app free $(free -m | awk '/^Mem/ {print $7}')"
    if [[ -n $app ]]; then silent=0; else silent=$((silent + 1)); fi
    # The emulator stops by itself about a minute after it stood still: where its threads wait is to be seen only before that.
    if [[ $silent -eq 2 && ! -s $out/emulator-threads.txt ]]; then
      { command -v gdb || sudo apt-get install -y gdb; } > /dev/null 2>&1 || true
      sudo timeout 30 gdb -p "${emulator%%,*}" -batch -ex "thread apply all bt 12" > "$out/emulator-threads.txt" 2>&1 || true
    fi
  done
) > "$out/load.txt" &
measuring=$!
walked=0
python3 "$(dirname "$0")/android-first-screens.py" "$out" "$package" || walked=$?
kill "$logging" "$measuring" 2> /dev/null || true
# When the emulator itself stands still or has died, adb waits for it until the job's limit.
if [[ -s $out/emulator-threads.txt ]] || ! timeout 30 adb get-state > /dev/null; then
  echo "The emulator stopped during the walk. Load (KB, %), the last lines of the app and the emulator, the kernel, the emulator's threads:" >&2
  tail -15 "$out/load.txt" >&2
  tail -60 "$out/logcat-walk.txt" | cut -c1-240 >&2
  sudo dmesg | tail -8 >&2
  grep -E "^(Thread|#)" "$out/emulator-threads.txt" 2> /dev/null | cut -c1-200 | head -700 >&2 || true
  exit 1
fi
adb logcat -d > "$out/logcat.txt"
if ! adb shell pidof "$package" > /dev/null; then
  echo "The app is not running any more." >&2
  grep -n -A20 "FATAL EXCEPTION" "$out/logcat.txt" >&2 || true
  exit 1
fi
if grep -q "FATAL EXCEPTION" "$out/logcat.txt"; then
  grep -n -A20 "FATAL EXCEPTION" "$out/logcat.txt" >&2
  exit 1
fi
if [[ $walked -ne 0 ]]; then
  exit "$walked"
fi
echo "The app started and is running; screenshot in $out/first-screen.png"
