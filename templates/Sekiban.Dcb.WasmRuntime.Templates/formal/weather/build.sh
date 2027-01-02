#!/usr/bin/env bash
set -euo pipefail
[[ $# == 0 ]] || exit 2
bash ../scripts/build-wasm.sh
