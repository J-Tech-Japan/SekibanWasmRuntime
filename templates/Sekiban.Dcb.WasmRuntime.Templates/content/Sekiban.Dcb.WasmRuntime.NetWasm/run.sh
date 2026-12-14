#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export RAYON_NUM_THREADS="${RAYON_NUM_THREADS:-4}"
work="$(mktemp -d)"
work="$(cd "$work" && pwd -P)"
trap 'rm -rf -- "$work"' EXIT
NetWasmOptimization=O3 NetWasmManagedMethodInlining=Auto dotnet run -c Release \
  --project Generator -- Domain/domain.json projection "$work/guest" --build
mkdir -p artifacts
cp "$work/guest/"{projection.wasm,sekiban-manifest.json} artifacts/
dotnet run -c Release --project Runner -- artifacts/projection.wasm
