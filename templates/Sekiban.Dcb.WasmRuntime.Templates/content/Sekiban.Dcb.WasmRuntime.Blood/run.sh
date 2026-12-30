#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export RAYON_NUM_THREADS="${RAYON_NUM_THREADS:-4}"
mkdir -p artifacts
bash blood/build.sh artifacts/projection.wasm
dotnet run -c Release --project Runner -- artifacts/projection.wasm
