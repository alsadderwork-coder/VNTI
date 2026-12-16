#!/usr/bin/env bash
# Builds the traveller wallet app (Platform/Mobile, ADR-026). Needs the maui-android workload:
#   dotnet workload install maui-android
# The net10.0 target compiles the shared pages and services anywhere. The Android target also needs the
# Android SDK (ANDROID_HOME, preinstalled on GitHub's ubuntu runners) and a JDK; skip it with SKIP_ANDROID=1.
# iOS builds need a Mac with Xcode and are not run here.
set -euo pipefail
cd "$(dirname "$0")/.."
# MSBuild reads environment variables as properties: adds the plain net10.0 library target (opt-in in the project).
export VntiSharedTarget=true
project=Platform/Mobile/Vnti.Wallet.App/Vnti.Wallet.App.csproj

if [[ "${SKIP_ANDROID:-0}" != "1" ]]; then
  : "${ANDROID_HOME:?set ANDROID_HOME to the Android SDK, or SKIP_ANDROID=1}"
  # MSBuild reads environment variables as properties: one restore then serves both targets.
  export AndroidSdkDirectory="$ANDROID_HOME"
fi

dotnet restore "$project"
dotnet build "$project" --no-restore -f net10.0 -c Debug

if [[ "${SKIP_ANDROID:-0}" != "1" ]]; then
  dotnet build "$project" --no-restore -f net10.0-android -c Debug
fi
