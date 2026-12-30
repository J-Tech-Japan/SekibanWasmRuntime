#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p out
export RAYON_NUM_THREADS=4
dotnet build host -c Release
if [[ $# == 0 ]]; then set -- blood rust csharp go; fi
for lang in "$@"; do
  case "$lang" in
    blood) bash blood/build.sh out/blood.wasm ;;
    rust)
      cargo build --locked --manifest-path rust/Cargo.toml --target wasm32-unknown-unknown --release
      cp "${CARGO_TARGET_DIR:-rust/target}/wasm32-unknown-unknown/release/stock.wasm" out/rust.wasm ;;
    go) tinygo build -target=wasip1 -buildmode=c-shared -opt=2 -scheduler=none -o out/go.wasm go/main.go ;;
    csharp)
      (
        work=$(mktemp -d "$PWD/out/build.XXXXXXXX")
        trap 'rm -rf -- "$work"' EXIT
        export DOTNET_CLI_HOME="$work/home" DOTNET_NOLOGO=1
        dotnet new install Sekiban.Dcb.WasmRuntime.Templates@2.5.0
        dotnet new sekiban-wasm -n CheckStock -o "$work/cs"
        bash "$work/cs/run.sh"
        cp "$work/cs/artifacts/projection.wasm" out/csharp.wasm
      ) ;;
    *) echo "Expected blood, rust, csharp or go" >&2; exit 2 ;;
  esac
  wasm-tools strip --all "out/$lang.wasm" -o "out/$lang.tmp"
  mv "out/$lang.tmp" "out/$lang.wasm"
  wasm-tools validate "out/$lang.wasm"
  dotnet host/bin/Release/net11.0/Bench.dll "out/$lang.wasm" verify
done
