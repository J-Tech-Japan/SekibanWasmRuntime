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
`Sekiban.Dcb.WithoutResult` `10.24.2` (the published `1.0.0-preview.7` template
predates it), while the generated AppHost pins `Sekiban.Dcb.WasmRuntime.Aspire` `1.0.0`.
These are package dependencies; the independently released runtime container
default remains the registry-verified `1.0.0-preview.7` image.

## Install

```bash
# From NuGet (after the templates package is published):
dotnet new install Sekiban.Dcb.WasmRuntime.Templates@1.0.0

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
├── MyWeather.Wasm/          NativeAOT-LLVM wasi-wasm reactor exposing the runtime ABI.
├── MyWeather.AppHost/       Aspire AppHost; AddSekibanWasmRuntime (from the
│                            Sekiban.Dcb.WasmRuntime.Aspire package) wires the public
│                            runtime container + Postgres.
├── MyWeather.Domain.Tests/  xUnit domain tests (IncludeTests=true, the default).
├── scripts/build-wasm.sh    Builds modules/MyWeather.wasm + config/sekiban-manifest.json.
├── scripts/smoke.sh         End-to-end smoke against the running container.
└── README.md
```

There is deliberately no solution file: the `.Wasm` project targets `wasi-wasm`
with NativeAOT-LLVM and must be built by `scripts/build-wasm.sh` (which
provisions the WASI SDK via Docker on macOS/Windows), never by a plain
`dotnet build`.

## Run

```bash
cd MyWeather
bash scripts/build-wasm.sh                # WASM module + runtime manifest
dotnet run --project MyWeather.AppHost    # Postgres + public runtime container
# or the end-to-end smoke (starts the AppHost itself):
bash scripts/smoke.sh
```

The runtime image tag defaults to `1.0.0-preview.7`; override with
`SAMPLE_RUNTIME_IMAGE_TAG`. Without Docker you can still build and test the
Domain/AppHost/Tests projects (`dotnet build`, `dotnet test`) — only the wasm
build (on macOS/Windows) and the live container run need Docker.

The AppHost and tests use .NET 11. The shared domain also targets .NET 10
for the NativeAOT WASI guest. The separately versioned preview.7 container uses .NET 10. The 1.0.0 standalone host uses .NET 11.

Prerequisites: .NET 11 SDK, .NET 10 SDK for native WASI builds, Docker.

## Package restore note (pre-publish)

Generated AppHosts reference the `Sekiban.Dcb.WasmRuntime.Aspire` NuGet
package. Until its first NuGet publish, pack it locally and add a local
package source next to the generated solution:

```bash
dotnet pack src/lib/Sekiban.Dcb.WasmRuntime.Aspire/Sekiban.Dcb.WasmRuntime.Aspire.csproj \
  -c Release -o <local-packages-dir>
```

`scripts/templates/test-sekiban-wasm-decider.sh` automates exactly this
(local source + nuget.org NuGet.config).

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
