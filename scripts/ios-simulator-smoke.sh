#!/usr/bin/env bash
# Builds the wallet app for the iOS simulator (no signing), installs it on an available iPhone simulator, starts it
# and takes a screenshot. Needs macOS with the Xcode version that the installed .NET iOS workload requires.
# Usage: scripts/ios-simulator-smoke.sh <output-dir>
set -euo pipefail
cd "$(dirname "$0")/.."
out=$1
mkdir -p "$out"
project=Platform/Mobile/Vnti.Wallet.App/Vnti.Wallet.App.csproj
rid="iossimulator-$(uname -m | sed 's/x86_64/x64/')"
dotnet build "$project" -f net10.0-ios -c Debug -r "$rid" -p:ApplicationVersion="${APP_VERSION:-1}"
app=$(find Platform/Mobile/Vnti.Wallet.App/bin/Debug/net10.0-ios/"$rid" -maxdepth 1 -name '*.app' | head -n 1)
[[ -n "$app" ]] || { echo "No .app bundle was built." >&2; exit 1; }

device=$(xcrun simctl list devices available -j | python3 -c '
import json, sys
devices = [d for runtime, ds in json.load(sys.stdin)["devices"].items() if "iOS" in runtime for d in ds if d["name"].startswith("iPhone")]
print(devices[-1]["udid"] if devices else "")')
[[ -n "$device" ]] || { echo "No iPhone simulator is available on this runner." >&2; exit 1; }
xcrun simctl boot "$device" || true
xcrun simctl bootstatus "$device" -b
xcrun simctl install "$device" "$app"
bundle=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$app/Info.plist")
xcrun simctl launch "$device" "$bundle"
sleep 20
xcrun simctl io "$device" screenshot "$out/first-screen.png"
xcrun simctl spawn "$device" launchctl list | grep -q "$bundle" || { echo "The app is not running 20 seconds after launch." >&2; exit 1; }
echo "The app started on the iOS simulator; screenshot in $out/first-screen.png"
