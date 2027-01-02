# `sekiban-wasm-decider` template

The `Sekiban.Dcb.WasmRuntime.Templates` package ships a `dotnet new` template
that generates a complete Aspire solution running a Decider-pattern domain on
the **public Sekiban WASM runtime container**
(`ghcr.io/j-tech-japan/sekiban-wasm-runtime-host`).

- Template short name: `sekiban-wasm-decider`
- Template identity: `Sekiban.Dcb.WasmRuntime.Aspire.Decider`
- Source name (replaced by `-n`): `SekibanDcbDecider`
- Package source tree: `templates/Sekiban.Dcb.WasmRuntime.Templates/`

In this repository's template source, the generated Domain pins
`Sekiban.Dcb.WithoutResult` `11.3.0`, while the generated AppHost pins `Sekiban.Dcb.WasmRuntime.Aspire` `2.4.0`.
These are package dependencies; the independently released runtime container
default is the `2.4.0` image.

## Verify the projection

The generated project uses .NET SDK 11.0.101 and Aspire 17.0.2.
Run `bash formal/verify.sh` in the project directory with elan installed.
It checks the Weather tag projector in Wasmtime, including fresh-instance
restore, even with `--IncludeTests false`. Normal builds do not need Lean.

## Install

```bash
# From NuGet (after the templates package is published):
dotnet new install Sekiban.Dcb.WasmRuntime.Templates@2.8.0

# From a locally packed nupkg (pre-publish / development):
dotnet pack templates/Sekiban.Dcb.WasmRuntime.Templates/Sekiban.Dcb.WasmRuntime.Templates.csproj \
  -c Release -o artifacts/packages
dotnet new install artifacts/packages/Sekiban.Dcb.WasmRuntime.Templates.*.nupkg
```

## Generate

```bash
dotnet new sekiban-wasm-decider -n MyWeather
```

| Option | Default | Effect |
| --- | --- | --- |
| `-n <name>` | output directory name | Replaces `SekibanDcbDecider` across project names, namespaces, scripts, and the wasm module name. |
| `--IncludeTests` | `true` | Generate the xUnit domain test project (`<name>.Domain.Tests`). Pass `--IncludeTests false` to omit it. |

## Generated layout

```text
MyWeather/
├── MyWeather.Domain/        Decider domain (events, commands, tag projector,
│                            multi-projection, queries) on Sekiban.Dcb.WithoutResult.
├── MyWeather.Wasm/          NetWasm GC guest exposing the runtime ABI.
├── MyWeather.AppHost/       Aspire AppHost; AddSekibanWasmRuntime (from the
│                            Sekiban.Dcb.WasmRuntime.Aspire package) wires the public
│                            runtime container + Postgres.
├── MyWeather.Domain.Tests/  xUnit domain tests (IncludeTests=true, the default).
├── scripts/build-wasm.sh    Builds modules/MyWeather.wasm + config/sekiban-manifest.json.
├── scripts/smoke.sh         End-to-end smoke against the running container.
└── README.md
```

The guest, domain, AppHost and tests use .NET 11. Use the .NET 11 SDK,
Bash, Python 3 and wasm-tools 1.264.0 on macOS or Linux. Docker runs the
public runtime container and PostgreSQL. The Runtime Host 2.4.0
image runs on .NET 11.

`scripts/build-wasm.sh` publishes the guest with NetWasm.Sdk 0.18.1 (GC, O3),
adapts the scalar WIT exports to the Sekiban ABI, strips debug sections and
hashes the resulting module for the manifest. Run it after changing the domain.

## Run

```bash
cd MyWeather
bash scripts/build-wasm.sh                # WASM module + runtime manifest
dotnet run --project MyWeather.AppHost    # Postgres + public runtime container
# or the end-to-end smoke (starts the AppHost itself):
bash scripts/smoke.sh
```

The runtime image tag defaults to `2.4.0`; override with
`SAMPLE_RUNTIME_IMAGE_TAG`.

## Upgrading an existing project

Generate a clean project alongside your existing code and port the domain
changes. Keep the WIT bindings, adapter and build script together. Remove
the old SDK 10 override under the guest and the LLVM feed configuration.
Keep the runtime packages at 2.4.0. The domain and guest reference the
WithoutResult line through the domain project.

## Validation and release lane

- Generation test: `bash scripts/templates/test-sekiban-wasm-decider.sh` —
  packs the template (and the Aspire dependency), installs it from the local
  nupkg, generates with `IncludeTests` on and off under a custom `-n` name,
  restores/builds Domain + AppHost, runs the generated tests (including the
  intentional no-tests shape), and verifies that no `SekibanDcbDecider` residue
  survives sourceName substitution.
- Runtime smoke: the generated `scripts/smoke.sh` records a Docker-only skip when
  Docker is unavailable; otherwise it proves health/readiness, commit,
  `tag-latest-sortable`, count `query`, `list-query`, and materialized-view
  catch-up through the public runtime container.
- Release lane: `.github/workflows/release-templates-preview.yml` — a
  published GitHub Release tagged `templates-v<version>` validates and (behind
  the protected `templates-release` environment) publishes the package.
  Releases with other tag prefixes are skipped. Publishing remains human-gated
  and is not exercised until the first-publish prerequisites are met.
