#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
compiler="SEKIBAN_GUEST_COMPILER"
if [[ ${1:-} == --compiler ]]; then
  case "${2:-}" in
    netwasm|dotnet|csharpc) compiler="$2"; shift 2 ;;
    *) echo "Expected --compiler netwasm|dotnet|csharpc" >&2; exit 2 ;;
  esac
fi
[[ $# == 0 ]] || { echo "Usage: bash run.sh [--compiler netwasm|dotnet|csharpc]" >&2; exit 2; }
export RAYON_NUM_THREADS="${RAYON_NUM_THREADS:-4}"
work="$(mktemp -d)"
work="$(cd "$work" && pwd -P)"
trap 'rm -rf -- "$work"' EXIT
NetWasmOptimization=O3 NetWasmManagedMethodInlining=Auto dotnet run -c Release \
  --project Generator -- Domain/domain.json projection "$work/guest" --build --compiler "$compiler"
mkdir -p artifacts
cp "$work/guest/"{projection.wasm,sekiban-manifest.json} artifacts/
[[ ${SEKIBAN_BUILD_ONLY:-0} == 1 ]] && exit 0
dotnet run -c Release --project Runner -- artifacts/projection.wasm
