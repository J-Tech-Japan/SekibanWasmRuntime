# Sekiban.Dcb.WasmRuntime.Templates

`dotnet new` templates for the
[Sekiban WASM Runtime](https://github.com/J-Tech-Japan/SekibanWasmRuntime).

## Install

```bash
dotnet new install Sekiban.Dcb.WasmRuntime.Templates@2.8.0
```

The generated app uses the target runtime package line `2.4.0`. <!-- release-lane: current-package-version -->
The template source in this repository pins the current Sekiban.Dcb baseline `11.3.0`. <!-- release-lane: current-dcb-version -->

## Verify the generated Wasm with Lean

Use .NET SDK 11.0.101 or later in the 11.0 line. Install [elan](https://lean-lang.org/install/)
only for formal verification. From any generated project, run `bash formal/verify.sh`.
The C# and Blood inventory templates use identical Lean models, fixtures and diagnostics.
Weather checks its tag projector with the same replay harness. Each project is
self-contained. The proofs cover the model, while the replay checks specific traces
in the generated Wasm. See `formal/README.md` for scope and troubleshooting.

## sekiban-wasm-blood

Run the inventory projection locally with a Blood guest and .NET 11 runner.
On macOS or Linux install [Blood 0.0.30](https://github.com/anomalyco/blood/releases/tag/v0.0.30)
with its standard library, wasm-ld, wasm-tools 1.264.0, Python 3.9+, Bash and
the .NET 11 SDK. Only this template needs Blood.

```bash
dotnet new sekiban-wasm-blood -n MyStock
cd MyStock
bash run.sh
```

Edit `blood/lib.blood` to change how the projection handles events.
The sample restores a snapshot in a fresh instance and checks for six items.

## sekiban-wasm

In Templates 2.8.0, select the projection compiler with
`dotnet new sekiban-wasm -n MyInventory --compiler netwasm`.
Experimental choices are `dotnet` (.NET 11 wasi-experimental workload, WASI SDK 33)
and `csharpc` (0.2.1-alpha on PATH, WASI SDK 27). Set WASI_SDK_PATH for these
builds as described in the generated README. The published 2.6.0 package
predates this option. The Aspire Decider still requires NetWasm.

Run an in-process stock projection with the .NET 11 SDK, Bash and wasm-tools
1.264.0 on macOS or Linux. Review the [compiler terms](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md).
The example builds a payload-only NetWasm 0.18.1 GC guest and restores a
snapshot under Wasmtime 51.0.2. It prints the remaining stock of six units.

```bash
dotnet new sekiban-wasm -n MyInventory
cd MyInventory
bash run.sh
```

The generated README also covers optional SQLite hosting on .NET 11.

## sekiban-wasm-decider

Generates an Aspire solution that hosts the **public runtime container**
(`ghcr.io/j-tech-japan/sekiban-wasm-runtime-host:2.4.0`) with a
Postgres event store:

The target runtime-host tag is `2.4.0`. <!-- release-lane: current-runtime-image-version -->

- a Decider-pattern weather domain on the public `Sekiban.Dcb.WithoutResult`
  package (events, commands, tag projector, multi-projection, queries);
- a .NET 11 NetWasm GC guest compiled to the runtime's WASM
  projector module by the included `scripts/build-wasm.sh`;
- an Aspire AppHost wiring the container, bind mounts, environment contract,
  and Postgres references through `Sekiban.Dcb.WasmRuntime.Aspire`'s single
  `AddSekibanWasmRuntime` call;
- an end-to-end smoke script (health/ready, command commit, tag-state
  readback, count query, list-query, and materialized-view catch-up) and an
  optional xUnit test project.

```bash
dotnet new sekiban-wasm-decider -n MyWeather
cd MyWeather
bash scripts/build-wasm.sh
dotnet run --project MyWeather.AppHost
```

Options:

| Option | Default | Effect |
| --- | --- | --- |
| `-n <name>` | directory name | Replaces the `SekibanDcbDecider` source name across projects, namespaces, and scripts. |
| `--IncludeTests` | `true` | Include the xUnit domain test project. |

The guest, domain, AppHost and tests use .NET 11. Use the .NET 11 SDK,
Bash, Python 3 and wasm-tools 1.264.0 on macOS or Linux. Docker runs the
public runtime container and PostgreSQL. The Runtime Host 2.4.0
image runs on .NET 11.

`scripts/build-wasm.sh` publishes the guest with NetWasm.Sdk 0.18.1 (GC, O3),
adapts the scalar WIT exports to the Sekiban ABI, strips debug sections and
hashes the resulting module for the manifest. Run it after changing the domain.

## License

Elastic License 2.0 — see the packaged LICENSE file.
