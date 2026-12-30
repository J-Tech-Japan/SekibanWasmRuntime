#!/usr/bin/env bash
set -euo pipefail
output=$1
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
(
  cd "$(dirname "$0")"
  blood check
  blood build --release --opt 3 --target wasm32-unknown-unknown --emit cdylib -o "$work/stock.wasm"
)
python3 "$(dirname "$0")/adapter.py" "$work/stock.wasm" "$work/guest.wasm"
wasm-tools strip --all "$work/guest.wasm" -o "$output"
wasm-tools validate "$output"
