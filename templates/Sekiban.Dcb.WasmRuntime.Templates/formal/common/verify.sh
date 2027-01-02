#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export RAYON_NUM_THREADS="${RAYON_NUM_THREADS:-4}"
command -v lake >/dev/null || { echo 'Install Lean via elan to run formal verification.' >&2; exit 2; }
lake build --wfail
lake exe transitions | diff -u transitions.json - || {
  echo 'FIXTURE_DRIFT: review Model.lean and regenerate transitions.json' >&2
  exit 1
}
if [[ ${1:-} == --built ]]; then
  shift
else
  bash build.sh "$@"
  set --
fi
[[ $# == 0 ]] || exit 2
dotnet run -c Release --project Check.csproj -- "$(cat module.txt)" transitions.json
