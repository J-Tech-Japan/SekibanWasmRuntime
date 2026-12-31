#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
if [[ ${1:-} == --native-aot || ( $# == 0 && -n ${WASM_PROJ:-} ) ]]; then
  [[ $# -le 1 ]] || exit 2
  exec "$root/scripts/wasm/build-native-aot.sh"
fi
compiler="netwasm"
if [[ ${1:-} == --compiler ]]; then
  case "${2:-}" in
    netwasm|dotnet|csharpc) compiler="$2"; shift 2 ;;
    *) echo "Expected --compiler netwasm|dotnet|csharpc" >&2; exit 2 ;;
  esac
fi
if [[ $# -gt 2 || ${1:-} == -* ]]; then
  echo "Usage: scripts/build-wasm.sh [--compiler netwasm|dotnet|csharpc] [domain.json [new-output-directory]] | --native-aot" >&2
  [[ ${1:-} == --help ]] && exit 0
  exit 2
fi
domain="${1:-$root/benchmarks/netwasm/Profiles/Stock/domain.json}"
domain="$(cd "$(dirname "$domain")" && pwd -P)/$(basename "$domain")"
dest="${2:-$root/artifacts/wasm/standalone}"
[[ -f "$domain" ]] || { echo "Missing domain: $domain" >&2; exit 1; }
[[ ! -e "$dest" && ! -L "$dest" ]] || { echo "Choose a new output directory: $dest" >&2; exit 1; }
mkdir -p -- "$(dirname "$dest")"
dest="$(cd "$(dirname "$dest")" && pwd -P)/$(basename "$dest")"
# Keep the generated project outside the checkout's central MSBuild configuration.
work="$(mktemp -d)"
work="$(cd "$work" && pwd -P)"
trap 'rm -rf -- "$work"' EXIT
cd "$root"
NetWasmOptimization=O3 NetWasmManagedMethodInlining=Auto dotnet run -c Release \
  --project benchmarks/netwasm/Generator -- "$domain" projection "$work/guest" --build --compiler "$compiler"
dotnet publish src/runtime/Sekiban.Dcb.WasmRuntime.Host -c Release \
  --no-self-contained -p:UseAppHost=false -o "$work/runtime"
cp "$work/guest/"{projection.wasm,sekiban-manifest.json} "$work/runtime/"
cp LICENSE NOTICE scripts/wasm/run.sh "$work/runtime/"
mkdir -- "$dest"
cp -R "$work/runtime/." "$dest/"
echo "Start the published runtime with $dest/run.sh"
