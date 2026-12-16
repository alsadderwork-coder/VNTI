#!/bin/sh
# Usage: run.sh <env file name or -> <project>
# Loads KEY=VALUE lines from /secrets/<env file> (written by Vnti.Admin dev-setup) into the process
# environment and starts /app/<project>/<project>.dll. Keys may contain '-' and values may contain
# spaces, so the lines are passed through env(1) instead of the shell's export.
set -eu
envfile="$1"
project="$2"
set --
if [ "$envfile" != "-" ]; then
  while IFS= read -r line || [ -n "$line" ]; do
    case "$line" in ''|'#'*) continue ;; esac
    set -- "$@" "$line"
  done < "/secrets/$envfile"
fi
cd "/app/$project"
exec env "$@" dotnet "$project.dll"
