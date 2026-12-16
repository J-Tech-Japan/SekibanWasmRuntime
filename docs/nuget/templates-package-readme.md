# Sekiban.Dcb.WasmRuntime.Templates

`dotnet new` templates for the
[Sekiban WASM Runtime](https://github.com/J-Tech-Japan/SekibanWasmRuntime).

## Install

```bash
dotnet new install Sekiban.Dcb.WasmRuntime.Templates@2.1.0
```

The generated app uses the target runtime package line `2.0.0`. <!-- release-lane: current-package-version -->
The template source in this repository pins the current Sekiban.Dcb baseline `11.0.1`; the published `1.0.0-preview.7` template predates it (see `docs/release/sdk-runtime-compatibility.md`). <!-- release-lane: current-dcb-version -->

## sekiban-wasm

Run an in-process stock projection with the .NET 11 SDK, Bash and wasm-tools
1.244.0 on macOS or Linux. Review the [compiler terms](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md).
The example builds a payload-only NetWasm 0.17.0 GC guest and restores a
snapshot under Wasmtime 50.0.1. It prints the remaining stock of six units.

```bash
dotnet new sekiban-wasm -n MyInventory
cd MyInventory
bash run.sh
```

The generated README also covers optional SQLite hosting on .NET 11.

## sekiban-wasm-decider

Generates an Aspire solution that hosts the **public runtime container**
(`ghcr.io/j-tech-japan/sekiban-wasm-runtime-host:1.0.0-preview.7`) with a
Postgres event store:

The registry-verified runtime-host tag is `1.0.0-preview.7`. <!-- release-lane: current-runtime-image-version -->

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
Bash, Python 3 and wasm-tools 1.244.0 on macOS or Linux. Docker runs the
public runtime container and PostgreSQL. The independently versioned
preview.7 image still hosts .NET 10.

`scripts/build-wasm.sh` publishes the guest with NetWasm.Sdk 0.17.0 (GC, O3),
adapts the scalar WIT exports to the Sekiban ABI, strips debug sections and
hashes the resulting module for the manifest. Run it after changing the domain.

## License

Elastic License 2.0 — see the packaged LICENSE file.
