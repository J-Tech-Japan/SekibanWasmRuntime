#!/usr/bin/env bash
#
# Build the sample's C# Decider domain to a runtime-loadable WASM module and
# generate the runtime manifest, into a stable artifact path. Run before the
# AppHost so the container has a module + manifest to mount.
#
# Outputs (git-ignored):
#   modules/SekibanDcbDecider.wasm
#   config/sekiban-manifest.json
#
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"
MODULES_DIR="$ROOT/modules"
CONFIG_DIR="$ROOT/config"
MODULE_NAME="SekibanDcbDecider.wasm"
for tool in dotnet python3 wasm-tools; do
  command -v "$tool" >/dev/null || { echo "Missing required build tool: $tool" >&2; exit 1; }
done
mkdir -p "$MODULES_DIR" "$CONFIG_DIR"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
dotnet publish SekibanDcbDecider.Wasm/SekibanDcbDecider.Wasm.csproj -c Release -o "$work"
python3 scripts/adapt.py "$work/SekibanDcbDecider.Wasm.wasm" "$work/decider.wasm"
cp "$work/decider.wasm" "$MODULES_DIR/$MODULE_NAME"
echo "[build-wasm] module: modules/$MODULE_NAME ($(wc -c < "$MODULES_DIR/$MODULE_NAME") bytes)"

# shellcheck source=effective-module-sha256.sh
source "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/effective-module-sha256.sh"
MODULE_SHA256="$(effective_module_sha256 "$MODULES_DIR/$MODULE_NAME")"

# Runtime manifest for the weather Decider domain (mounted into the container).
cat > "$CONFIG_DIR/sekiban-manifest.json" <<JSON
{
  "defaultModulePath": "/app/modules/$MODULE_NAME",
  "queryAssemblyVersion": "wasm",
  "eventTypes": [
    "WeatherForecastCreated",
    "WeatherForecastLocationUpdated",
    "WeatherForecastDeleted"
  ],
  "projectors": [
    {
      "projectorName": "WeatherForecastProjector",
      "modulePath": "/app/modules/$MODULE_NAME",
      "abiKind": "wasi-preview1",
      "moduleVersion": "1.0.0",
      "projectorVersion": "v1"
    },
    {
      "projectorName": "WeatherForecastMultiProjection",
      "modulePath": "/app/modules/$MODULE_NAME",
      "abiKind": "wasi-preview1",
      "moduleVersion": "1.0.0",
      "projectorVersion": "1.0.0"
    }
  ],
  "queryProjectors": {
    "GetWeatherForecastCountQuery": "WeatherForecastMultiProjection",
    "GetWeatherForecastListQuery": "WeatherForecastMultiProjection",
    "WeatherForecastListQuery": "WeatherForecastMultiProjection"
  },
  "materializedViews": [
    {
      "viewName": "WeatherForecast",
      "viewVersion": 1,
      "abiVersion": "sekiban-wasm-mv/1",
      "capabilities": ["query-rows"],
      "moduleSha256": "$MODULE_SHA256",
      "modulePath": "/app/modules/$MODULE_NAME",
      "logicalTables": [
        "weather_forecast"
      ]
    }
  ]
}
JSON

echo "[build-wasm] manifest: config/sekiban-manifest.json"
echo "[build-wasm] OK"
