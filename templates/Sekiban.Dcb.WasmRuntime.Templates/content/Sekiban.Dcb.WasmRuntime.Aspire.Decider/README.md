# SekibanDcbDecider

A Sekiban WASM Runtime solution generated from the `sekiban-wasm-decider`
template: a Decider-pattern weather domain compiled to a WASM projector
module, hosted by the **public runtime container**
(`ghcr.io/j-tech-japan/sekiban-wasm-runtime-host`) with a Postgres event store
through Aspire.

## Layout

```text
SekibanDcbDecider.Domain/        Decider domain (events, commands, tag projector,
                                 multi-projection, queries) on Sekiban.Dcb.WithoutResult.
SekibanDcbDecider.Wasm/          .NET 11 NetWasm guest and WIT bindings.
SekibanDcbDecider.AppHost/       Aspire AppHost: AddSekibanWasmRuntime wires the public
                                 container + Postgres (SekibanDcb event store and
                                 DcbMaterializedViewPostgres for materialized views).
SekibanDcbDecider.Domain.Tests/  xUnit tests for the domain (generated when
                                 IncludeTests=true, the default).
scripts/build-wasm.sh            Builds modules/SekibanDcbDecider.wasm + config/sekiban-manifest.json.
scripts/smoke.sh                 End-to-end smoke: health/ready, commit, tag-state
                                 readback, count/list-query, and materialized-view
                                 catch-up against the running container.
```

## Run

```bash
# 1. Build the WASM module + runtime manifest:
bash scripts/build-wasm.sh

# 2. Start everything (Postgres + public runtime container):
dotnet run --project SekibanDcbDecider.AppHost

# or run the end-to-end smoke instead (starts the AppHost itself):
bash scripts/smoke.sh
```

The runtime image tag defaults to `2.4.0`; override with
`SAMPLE_RUNTIME_IMAGE_TAG`.

The smoke script exercises health/readiness, commit, tag-latest-sortable,
count/list-query, and materialized-view catch-up through the running container.

## Build and test

```bash
dotnet build SekibanDcbDecider.Domain
dotnet build SekibanDcbDecider.AppHost
dotnet test SekibanDcbDecider.Domain.Tests   # when generated with IncludeTests=true
```

The guest, domain, AppHost and tests use .NET 11. Use the .NET 11 SDK (11.0.101 or later in the 11.0 line),
Bash, Python 3 and wasm-tools 1.264.0 on macOS or Linux. Docker runs the
public runtime container and PostgreSQL. The Runtime Host 2.4.0
image runs on .NET 11.

`scripts/build-wasm.sh` publishes the guest with NetWasm.Sdk 0.18.1 (GC, O3),
adapts the scalar WIT exports to the Sekiban ABI, strips debug sections and
hashes the resulting module for the manifest. Run it after changing the domain.

Both the domain and guest use Sekiban.Dcb.WithoutResult 11.3.0. The guest
deserializes registered event payloads and calls the same Apply methods as
the domain projectors. Register new events in WeatherDomainTypes and
DomainJsonContext and update the manifest in scripts/build-wasm.sh.

## Optional Lean verification

With [elan](https://lean-lang.org/install/) installed, run `bash formal/verify.sh`
from this directory. This checks the model, rebuilds the Wasm and compares live
and restored projections. See [formal/README.md](formal/README.md).
The single-tag Weather model checks missing, active and deleted states.
It proves deletion is idempotent, a move preserves the deletion flag and
a history without creation leaves a missing tag missing. The nine replay
steps observe location and deletion, not timestamps, queries or the MV.
Use Aspire 17.0.2 for the AppHost. Formal verification also works without xUnit.
