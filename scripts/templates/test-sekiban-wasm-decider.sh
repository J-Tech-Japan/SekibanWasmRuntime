#!/usr/bin/env bash
# SWR-G090 template generation test.
#
# Repeatable pack/install/generate/build validation for the
# sekiban-wasm and sekiban-wasm-decider templates:
#   1. Check the explicit template dependency pins against the current release
#      lane and consumer-document defaults.
#   2. dotnet pack Sekiban.Dcb.WasmRuntime.Templates (and the
#      Sekiban.Dcb.WasmRuntime.Aspire dependency, so generated AppHosts can
#      restore it from a local source until the first NuGet publish).
#   3. dotnet new install from the local nupkg in an isolated CLI home.
#   4. Build and replay a NetWasm stock example. Generate Decider with IncludeTests=true and IncludeTests=false under a temp dir
#      using a custom -n name.
#   5. Restore/build the generated Domain, AppHost, and (when present) Tests
#      projects; run the generated tests.
#   6. Verify sourceName substitution left no SekibanDcbDecider residue.
#   7. Uninstall the template package.
#
# Both C# guests use .NET 11 and NetWasm. CI also runs the Blood guest. The live smoke also needs Docker.
set -uo pipefail

cd "$(git rev-parse --show-toplevel)"
ROOT="$(pwd)"

PKG_DIR="${TEMPLATE_TEST_PKG_DIR:-$ROOT/artifacts/template-test/packages}"
WORK_DIR="${TEMPLATE_TEST_WORK_DIR:-$ROOT/artifacts/template-test/work}"
CLI_HOME="${TEMPLATE_TEST_CLI_HOME:-$WORK_DIR/dotnet-cli-home}"
TEMPLATE_PROJ="templates/Sekiban.Dcb.WasmRuntime.Templates/Sekiban.Dcb.WasmRuntime.Templates.csproj"
ASPIRE_PROJ="src/lib/Sekiban.Dcb.WasmRuntime.Aspire/Sekiban.Dcb.WasmRuntime.Aspire.csproj"
PACKAGE_ID="Sekiban.Dcb.WasmRuntime.Templates"
CUSTOM_NAME="AcmeWeather"

log() { printf '[template-test] %s\n' "$*"; }
fail() { log "FAIL: $*"; exit 1; }

cleanup() {
  dotnet new uninstall "$PACKAGE_ID" >/dev/null 2>&1 || true
}
trap cleanup EXIT

rm -rf "$PKG_DIR" "$WORK_DIR"
mkdir -p "$PKG_DIR" "$WORK_DIR"
export DOTNET_CLI_HOME="$CLI_HOME"

log "checking template dependency/version drift"
python3 scripts/templates/check-template-version-drift.py \
  || fail "template dependency/version drift check failed"

# The work dir lives under the repo, so stop the repo's Directory.Build.props /
# Directory.Packages.props (central package management) from flowing into the
# generated consumer projects — real consumers build outside this repo.
printf '<Project />\n' > "$WORK_DIR/Directory.Build.props"
printf '<Project />\n' > "$WORK_DIR/Directory.Build.targets"
printf '<Project />\n' > "$WORK_DIR/Directory.Packages.props"

# Optional version override so the templates-v* release lane can validate the
# exact version it would publish (the Aspire dependency keeps the repo version;
# generated AppHosts pin it independently).
TEMPLATE_PACK_ARGS=()
if [[ -n "${TEMPLATE_TEST_PACKAGE_VERSION:-}" ]]; then
  TEMPLATE_PACK_ARGS+=("-p:Version=${TEMPLATE_TEST_PACKAGE_VERSION}")
  log "using template package version override ${TEMPLATE_TEST_PACKAGE_VERSION}"
fi

# Generated AppHosts pin Sekiban.Dcb.WasmRuntime.Aspire to the lane package version
# (currently 2.4.0). Until that version is on NuGet, pack it locally at the
# same version the template expects so restore/build does not hit NU1102.
ASPIRE_PACK_VERSION="${TEMPLATE_TEST_ASPIRE_PACKAGE_VERSION:-${RUNTIME_PACKAGE_VERSION:-2.4.0}}"

log "packing $PACKAGE_ID and Sekiban.Dcb.WasmRuntime.Aspire@${ASPIRE_PACK_VERSION}"
dotnet pack "$TEMPLATE_PROJ" -c Release -o "$PKG_DIR" --nologo "${TEMPLATE_PACK_ARGS[@]+"${TEMPLATE_PACK_ARGS[@]}"}" >/dev/null || fail "template pack failed"
dotnet pack "$ASPIRE_PROJ" -c Release -o "$PKG_DIR" --nologo "-p:Version=${ASPIRE_PACK_VERSION}" >/dev/null || fail "Aspire package pack failed"

# Use the same release candidates for the stock runner before public indexing.
for project in Sekiban.Dcb.WasmRuntime Sekiban.Dcb.WasmRuntime.Wasmtime; do
  dotnet pack "src/lib/$project/$project.csproj" -c Release -o "$PKG_DIR" --nologo "-p:Version=$ASPIRE_PACK_VERSION" >/dev/null || fail "$project pack failed"
done

TEMPLATE_NUPKG="$(ls "$PKG_DIR"/$PACKAGE_ID.*.nupkg | head -1)"
[[ -s "$TEMPLATE_NUPKG" ]] || fail "no template nupkg produced"

log "installing template from ${TEMPLATE_NUPKG#$ROOT/}"
dotnet new uninstall "$PACKAGE_ID" >/dev/null 2>&1 || true
dotnet new install "$TEMPLATE_NUPKG" >/dev/null || fail "dotnet new install failed"

# Generated AppHosts reference Sekiban.Dcb.WasmRuntime.Aspire; until the first
# NuGet publish it restores from this local source.
cat > "$WORK_DIR/NuGet.config" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local-template-test" value="$PKG_DIR" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
EOF

check_formal_files() {
  local dir="$1"
  for file in Model.lean Main.lean lean-toolchain lakefile.toml lake-manifest.json transitions.json verify.sh build.sh module.txt Check.csproj Program.cs README.md; do
    [[ -s "$dir/formal/$file" ]] || fail "missing formal/$file in $dir"
  done
}

verify_formal() {
  local dir="$1"
  check_formal_files "$dir"
  if [[ "${TEST_LEAN_REPLAY:-0}" == 1 ]]; then
    bash "$dir/formal/verify.sh" --built || fail "Lean replay failed in $dir"
  fi
}

generate_and_build() {
  local name="$1" include_tests="$2" out_dir="$WORK_DIR/$1-tests-$2"
  log "generating $name (IncludeTests=$include_tests)"
  mkdir -p "$out_dir"
  (cd "$out_dir" && dotnet new sekiban-wasm-decider -n "$name" --IncludeTests "$include_tests" >/dev/null) \
    || fail "generation failed ($name, IncludeTests=$include_tests)"
  local sol="$out_dir/$name"
  local guest="$sol/$name.Wasm/$name.Wasm.csproj"
  grep -Fq 'NetWasm.Sdk/0.18.1' "$guest" || fail "expected NetWasm guest"
  grep -Fq '<TargetFramework>net11.0-netwasm</TargetFramework>' "$guest" || fail "expected .NET 11 guest"
  grep -Fq '<NetWasmGarbageCollector>NetWasm</NetWasmGarbageCollector>' "$guest" || fail "expected NetWasm GC"
  [[ ! -e "$sol/$name.Wasm/global.json" && ! -e "$sol/NuGet.wasm.config" ]] || fail "unexpected SDK or WASI override"
  check_formal_files "$sol"
  if [[ "${TEST_LEAN_REPLAY:-0}" == 1 ]]; then
    bash "$sol/formal/verify.sh" || fail "Weather Lean build and replay (IncludeTests=$include_tests)"
  elif [[ "$include_tests" == "true" ]]; then
    (cd "$sol" && bash scripts/build-wasm.sh) || fail "generated decider build failed"
  fi
  if [[ "$include_tests" == "true" || "${TEST_LEAN_REPLAY:-0}" == 1 ]]; then
    [[ -s "$sol/modules/$name.wasm" && -s "$sol/config/sekiban-manifest.json" ]] || fail "missing decider artifacts"
  fi

  if [[ "$include_tests" == "true" ]]; then
    [[ -d "$sol/$name.Domain.Tests" ]] || fail "Tests project missing with IncludeTests=true"
  else
    [[ ! -d "$sol/$name.Domain.Tests" ]] || fail "Tests project present with IncludeTests=false"
  fi

  cp "$WORK_DIR/NuGet.config" "$sol/NuGet.config"

  log "restoring $name.Domain"
  (cd "$sol" && dotnet restore "$name.Domain/$name.Domain.csproj" --configfile "$sol/NuGet.config" --nologo) \
    || fail "generated Domain restore failed ($name, IncludeTests=$include_tests)"

  log "restoring $name.AppHost (Aspire package from the local source)"
  (cd "$sol" && dotnet restore "$name.AppHost/$name.AppHost.csproj" --configfile "$sol/NuGet.config" --nologo) \
    || fail "generated AppHost restore failed ($name, IncludeTests=$include_tests)"

  if [[ "$include_tests" == "true" ]]; then
    log "restoring $name.Domain.Tests"
    (cd "$sol" && dotnet restore "$name.Domain.Tests/$name.Domain.Tests.csproj" --configfile "$sol/NuGet.config" --nologo) \
      || fail "generated tests restore failed ($name)"
  fi

  log "building $name.Domain"
  (cd "$sol" && dotnet build "$name.Domain/$name.Domain.csproj" -c Release --nologo -v quiet --no-restore) \
    || fail "generated Domain build failed ($name, IncludeTests=$include_tests)"

  log "building $name.AppHost (Aspire package from the local source)"
  (cd "$sol" && dotnet build "$name.AppHost/$name.AppHost.csproj" -c Release --nologo -v quiet --no-restore) \
    || fail "generated AppHost build failed ($name, IncludeTests=$include_tests)"

  if [[ "$include_tests" == "true" ]]; then
    log "building $name.Domain.Tests"
    (cd "$sol" && dotnet build "$name.Domain.Tests/$name.Domain.Tests.csproj" -c Release --nologo -v quiet --no-restore) \
      || fail "generated tests build failed ($name)"
    log "running $name.Domain.Tests"
    (cd "$sol" && dotnet test "$name.Domain.Tests/$name.Domain.Tests.csproj" -c Release --nologo -v quiet --no-build --no-restore) \
      || fail "generated tests failed ($name)"
  else
    # The false shape intentionally has no test project. `dotnet test` on the
    # generated Domain still validates that the test target is a clean no-op
    # after its restore/build, rather than silently skipping the shape.
    log "checking $name.Domain test target (IncludeTests=false has no test project)"
    (cd "$sol" && dotnet test "$name.Domain/$name.Domain.csproj" -c Release --nologo -v quiet --no-build --no-restore) \
      || fail "generated no-tests shape test target failed ($name)"
  fi

  # sourceName substitution must leave no residue anywhere in the output.
  # (grep, not rg: this also runs on stock CI runners.)
  if grep -rn "SekibanDcbDecider" "$sol" --exclude-dir=obj --exclude-dir=bin >/dev/null 2>&1; then
    grep -rn "SekibanDcbDecider" "$sol" --exclude-dir=obj --exclude-dir=bin | head -5 >&2
    fail "residual SekibanDcbDecider strings found in $sol"
  fi
  [[ -d "$sol/$name.AppHost/bin/Release/net11.0" && -d "$sol/$name.Domain/bin/Release/net11.0" ]] \
    || fail "expected .NET 11 application and domain"
  log "$name (IncludeTests=$include_tests) OK"
}

if [[ "${TEST_LEAN_REPLAY:-0}" == 1 && "${TEST_BLOOD_REPLAY:-0}" != 1 ]]; then
  fail "set TEST_BLOOD_REPLAY=1 for cross-language Lean checks"
fi

log "checking stock compiler choices"
if dotnet new sekiban-wasm -n Invalid --compiler bogus -o "$WORK_DIR/Invalid"; then
  fail "accepted an unknown compiler"
fi
for compiler in dotnet csharpc; do
  sample="$WORK_DIR/Stock$compiler"
  dotnet new sekiban-wasm -n "Stock$compiler" -o "$sample" --compiler "$compiler" || fail "$compiler generation"
  grep -Fq "compiler=\"$compiler\"" "$sample/run.sh" || fail "$compiler selection"
  [[ -f "$sample/Generator/Templates/Reactor.props" ]] || fail "missing reactor settings"
  if [[ "${TEST_GUEST_COMPILERS:-0}" == 1 ]]; then
    sdk="${DOTNET_WASI_SDK_PATH:?}"
    if [[ "$compiler" == csharpc ]]; then sdk="${CSHARPC_WASI_SDK_PATH:?}"; fi
    WASI_SDK_PATH="$sdk" bash "$sample/run.sh" || fail "$compiler build and replay"
    verify_formal "$sample"
  fi
done

log "checking the independent Blood stock template"
blood_stock="$WORK_DIR/AcmeBlood"
dotnet new sekiban-wasm-blood -n AcmeBlood -o "$blood_stock" || fail "Blood generation failed"
for file in blood/{lib.blood,package.blood,adapter.py,build.sh} Runner/{Program.cs,AcmeBlood.csproj} run.sh README.md; do
  [[ -s "$blood_stock/$file" ]] || fail "missing Blood template file $file"
done
cmp benchmarks/stock/blood/lib.blood "$blood_stock/blood/lib.blood" || fail "Blood sample drift"
dotnet build "$blood_stock/Runner" -c Release || fail "Blood runner build failed"
if [[ "${TEST_BLOOD_REPLAY:-0}" == 1 ]]; then
  bash "$blood_stock/run.sh" || fail "Blood build or snapshot replay failed"
fi
verify_formal "$blood_stock"

log "generating and executing the .NET 11 NetWasm projection"
stock="$WORK_DIR/AcmeStock"
(cd "$WORK_DIR" && dotnet new sekiban-wasm -n AcmeStock) || fail "stock generation failed"
grep -Fq 'compiler="netwasm"' "$stock/run.sh" || fail "stock default changed"
[[ -f "$stock/Runner/AcmeStock.csproj" ]] || fail "stock project was not renamed"
grep -q 'NetWasm.Sdk/0.18.1"' "$stock/Generator/Templates/Guest.xml" || fail "expected NetWasm.Sdk 0.18.1"
(cd "$stock" && bash run.sh) || fail "stock build or replay failed"
verify_formal "$stock"
cmp "$stock/formal/transitions.json" "$blood_stock/formal/transitions.json" || fail "stock fixture drift"
if [[ "${TEST_LEAN_REPLAY:-0}" == 1 ]]; then
  # Both guests must reject the same wrong expectation at exactly the same step.
  python3 - "$stock/formal/transitions.json" "$WORK_DIR/wrong.json" <<'PYTHON' || fail "negative fixture"
import json, sys
from pathlib import Path
doc = json.loads(Path(sys.argv[1]).read_text())
doc["cases"][0]["events"][1]["expected"]["quantity"] = 5
Path(sys.argv[2]).write_text(json.dumps(doc))
PYTHON
  for dir in "$stock" "$blood_stock"; do
    if dotnet run --no-build -c Release --project "$dir/formal/Check.csproj" -- \
      "$dir/artifacts/projection.wasm" "$WORK_DIR/wrong.json" 2>"$dir/mismatch.log"; then
      fail "incorrect expectation passed for $dir"
    fi
    grep -Fxq 'PROJECTION_MISMATCH inventory/2 Dispatched live: quantity expected 5, got 6' "$dir/mismatch.log" \
      || fail "unexpected mismatch for $dir"
  done
fi
[[ -s "$stock/artifacts/sekiban-manifest.json" ]] || fail "stock manifest missing"
(cd "$stock" && RAYON_NUM_THREADS=2 dotnet run --no-build -c Release --project Runner -- artifacts/projection.wasm) \
  || fail "stock replay with two workers failed"

generate_and_build "$CUSTOM_NAME" true
generate_and_build "$CUSTOM_NAME" false

# The runtime runner can pull ResultBoxes for ISerializedDcbClient. Generated
# application code must never opt into it or the DCB WithResult API.
python3 - "$stock" "$WORK_DIR/$CUSTOM_NAME-tests-true/$CUSTOM_NAME" "$WORK_DIR/$CUSTOM_NAME-tests-false/$CUSTOM_NAME" <<'PYTHON' || fail "template result contract"
import json, pathlib, re, sys
for path in (file for root in sys.argv[1:] for file in pathlib.Path(root).rglob("*")):
    if path.name == "project.assets.json":
        deps = json.loads(path.read_text())["libraries"]
        stale = [dep for dep, meta in deps.items()
                 if meta["type"] == "package" and dep.startswith("Sekiban.Dcb.")
                 and not dep.startswith("Sekiban.Dcb.WasmRuntime") and not dep.endswith("/11.3.0")]
        if stale:
            raise SystemExit(f"Expected DCB 11.3.0 in {path}, found {stale}")
        if any("withresult" in dep.lower() for dep in deps):
            raise SystemExit(f"Unexpected WithResult dependency in {path}")
        if ".Wasm/obj/" in path.as_posix() or ".Domain/obj/" in path.as_posix():
            if "Sekiban.Dcb.WithoutResult/11.3.0" not in deps or any(dep.startswith("ResultBoxes/") for dep in deps):
                raise SystemExit(f"Expected pure WithoutResult dependencies in {path}")
    elif path.suffix in {".cs", ".csproj", ".xml"} and not {"bin", "obj"}.intersection(path.parts):
        if re.search(r"\bWithResult\b|\bResultBox(?:es)?\b", path.read_text(), re.IGNORECASE):
            raise SystemExit(f"Unexpected result wrapper in {path}")
PYTHON

log "uninstalling $PACKAGE_ID"
dotnet new uninstall "$PACKAGE_ID" >/dev/null || fail "dotnet new uninstall failed"

log "PASS: pack/install/generate/build/residue checks all succeeded"
exit 0
