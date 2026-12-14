#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"
case "${1:-}" in
  --low-memory) export RAYON_NUM_THREADS=2; shift ;;
  *) export RAYON_NUM_THREADS=4 ;;
esac
export SEKIBAN_MANIFEST_PATH="$PWD/sekiban-manifest.json"
export SEKIBAN_SERVICE_ID="${SEKIBAN_SERVICE_ID:-standalone}"
export SEKIBAN_PROJECTION_MODE=memory-only
# A pooled {} reset cannot reproduce arbitrary GenerateInitialPayload values.
export SEKIBAN_WASM_POOL_SIZE=0
export SEKIBAN_STORAGE_PROVIDER="${SEKIBAN_STORAGE_PROVIDER:-sqlite}"
export ASPNETCORE_URLS="${ASPNETCORE_URLS:-http://127.0.0.1:5080}"
exec dotnet Sekiban.Dcb.WasmRuntime.Host.dll "$@"
