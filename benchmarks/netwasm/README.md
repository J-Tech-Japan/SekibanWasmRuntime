# NetWasm weather replay experiment

Run locally with `python3 benchmarks/netwasm/run.py` from the repository root.
For 1,024,000 timed updates per guest, add `--processes 1 --rounds 100`.
Run one benchmark at a time. Builds and JSON reports go under the ignored
`benchmarks/netwasm/artifacts` directory. Each report contains module hashes,
per-process peak RSS in bytes and per-round timings, state hashes and linear memory.

## Requirements

Use Linux or macOS, Python 3.9+, .NET SDK 10.0.401, and
[wasm-tools](https://github.com/bytecodealliance/wasm-tools) 1.244.0 on PATH.
The experiment restores [NetWasm.Sdk](https://github.com/zion-sati/NetWasm)
0.16.1 from NuGet. Check the compiler's [license](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md)
before use. This project is outside the normal solution and release builds.

Initialize the pinned external/wasmtime-dotnet submodule. Build the baseline
component extraction shim with
`cargo build --release --locked --manifest-path external/wasmtime-dotnet/native/wasmtime-preview2-shim/Cargo.toml`
or point `WASMTIME_PREVIEW2_SHIM_PATH` to that library. Use a clean checkout.
The baseline is the checked-in `src/internalUsages/cs/modules/csharp-weather.wasm`
and rebuilding that file changes the comparison.

## What runs

Each trial starts a new .NET process with one Wasmtime store and one
`WasmtimePrimitiveProjectionInstance`. The default rotates four variants over
five trials. Each process seeds 256 forecasts, warms up with 10,240 updates,
mutates and restores a snapshot, then measures ten rounds of 10,240 updates.
Each round checks every location and temperature and compares the entire
serialized state against the baseline via SHA-256. A mismatch fails the run.

The guest links the existing WeatherForecastMultiProjection source. Only
creation and location updates are supported. This projector reads the payload
alone, so the adapter supplies empty metadata and tags and no domain services.
It uses source-generated JSON and skips the general dispatch registry, queries
and other projection types. It has no Orleans or Roslyn runtime dependency.
It is an experimental workload, unsuitable for hosting arbitrary guests.

The adapter in run.py targets the pinned SDK's scalar core module exports.
It adds Sekiban ABI names, forwards primitive arguments and invokes the
corresponding canonical post-return hooks. The host frees event buffers and
packed snapshot data via dealloc. The script validates the resulting module.
Recheck the adapter when upgrading the SDK.

## Reading the numbers

- Warm time is the median across timed rounds, including input formatting,
  host calls, JSON decoding and projection. Snapshotting, validation, loading,
  database access and networking are outside the timer.
- Final linear memory is the median capacity of the guest memory after replay.
  It includes runtime and allocator space. Live object size can be smaller.
- Peak RSS is the median process high-water mark from wait4. It includes .NET,
  Wasmtime compilation, native code and guest pages. It depends on the host CPU
  and allocation behavior. It cannot predict per-instance production memory.
- Compare the three NetWasm builds to study GC selection. The baseline includes
  a larger set of features, so the difference from that guest also reflects
  guest scope, dispatch, metadata handling, tooling and module size.

## Example measurements

Apple M4 Max, macOS arm64, .NET 10.0.401, Wasmtime 50.0.1, baseline SHA-256
`e41ce8a95c7c049301bfd464feede857471132d69fa66da3137439a5f631b7a3`.
All snapshots matched, including the separate million-update replay.

| Guest | Default warm ms / 10,240 | Final linear MiB | Peak RSS MiB | Long run final linear MiB |
| --- | ---: | ---: | ---: | ---: |
| Existing C# guest | 58.32 | 54.69 | 991.67 | 54.69 |
| Compact | 39.50 | 3.00 | 151.86 | 3.00 |
| NetWasm | 31.09 | 10.94 | 154.98 | 10.94 |
| NetWasmGen | 34.58 | 11.06 | 155.94 | 11.06 |

Compact used the least guest memory. NetWasm had the lowest median time on
this workload. These observations are local measurements, with no performance
threshold imposed on other machines.

### Artifact sizes

The runner measures the exact input file for each variant after timing. The
baseline file is a component containing multiple projectors. Each experimental
file is a standalone weather core module including its ABI adapter. The gzip
column uses Python gzip level 9 with mtime zero as a transfer-size estimate.
It excludes the .NET host, native runtime and any container layers.

| Guest | Wasm bytes | gzip bytes |
| --- | ---: | ---: |
| Existing C# guest | 35,946,329 | 7,964,674 |
| Compact | 921,183 | 245,395 |
| NetWasm | 925,297 | 247,470 |
| NetWasmGen | 933,604 | 249,798 |

The adapter adds 180 bytes to each pinned SDK output in this run. The size
difference from the baseline includes the reduced feature set. Compare builds
with identical exports before estimating savings for an existing application.

## Internal C# guest with NetWasm GC

Initialize both submodules (including submodules/Sekiban), then run
`python3 benchmarks/netwasm/run.py --full`. This compares only the checked-in
component and a NetWasm GC core module with all nine projection ABI functions.
Find the adapted module at `artifacts/Full/projection.wasm` and results in
`artifacts/full-5x10.json` for the default counts. The size comparison includes
the different module formats. It does not isolate the effect of GC.

A separate process checks each module before timing. It checks initial snapshots and representative mutations for all eleven
projector kinds, exercises the batch export directly and checks filtered count
and list queries. Equipment snapshots have a legacy limitation described below.
These checks cover selected transitions and valid inputs. The timed workload remains single-event weather updates.

Full links the internal guest source, including the AOT event registrations and
payload binder. The NETWASM_BENCHMARK build uses WIT entry points, skips the
unused projector and tag registries and supplies empty event metadata IDs and
sortable IDs. The current projectors use the event payload and the weather list
ignores the domain and safe window arguments. Recheck these assumptions before
changing any projector. This is an opt-in benchmark and does not establish
production compatibility or change the default artifact.

## .NET 11 and guest-owned weather state

Run `python3 benchmarks/netwasm/run.py --net11` with the .NET 11 SDK and runtime
installed. The local net11/global.json selects the SDK for this mode only.
The runner targets net11.0 and the guest entry assembly targets net11.0-netwasm.
Referenced domain and Wasmtime libraries still target net10.0. The standalone
module uses NetWasm GC regardless of the host runtime's garbage collector.

Compare the checked-in guest, Copy11 and Owned11 with the same .NET 11 runner.
Both new guests build from Full with all nine exports. Only Owned11 defines
OWNED_FORECASTS. Its weather list instance owns a dictionary created at
initialization or reconstructed from JSON. No prior object escapes to the
host. Each event updates that dictionary in place. Do not use ApplyOwned with
shared state or retained object snapshots. Ordinary Project calls keep their
copy semantics. The contract check also deletes a forecast, verifies the
filtered count and restores the previous JSON snapshot.

Use artifacts/Copy11/projection.wasm and artifacts/Owned11/projection.wasm
for other workloads. The default report is artifacts/net11-5x10.json.

## Internal candidate validation

Use a clean checkout and the .NET 11 prerequisites above. Run
`python3 benchmarks/netwasm/candidate.py` separately from any other build.
The command pins the checked-in reference by SHA-256. Running the normal
C# Wasm build first can replace that file. Use a fresh checkout in that case.
Run the negative checks from this directory with `python3 -m unittest test_candidate`.

The command builds Copy11 and Owned11 in temporary output directories, checks
the nine ABI functions, and transfers snapshots into fresh stores in both
directions. It compares every saved weather state hash for one warm-up and
100 measured rounds of 10,240 updates. The provisional local budgets are
5 MiB for the adapted binary and 32 MiB for sampled linear capacity during
this fixed-cardinality replay. These are regression checks for this workload.
Peak process RSS includes Wasmtime compilation and is recorded separately.

The pinned legacy binary currently fails the active equipment rollback test.
Expect a nonzero exit and a diagnostic rejected-*.json report under artifacts.
The command submits the actual active snapshot to the old reader. A mismatch
prevents staging. Use --net11 on run.py for experimental modules only.

After all checks pass a new `artifacts/candidate-<sha256>/` directory contains
only `csharp-weather-netwasm.wasm` and `manifest.json`. Existing output is
preserved. This command neither publishes nor changes the default. Check the
manifest against the file with `shasum -a 256`. The manifest is unsigned.

### Compatibility limits before release

* The checked-in guest writes {} for both empty and active equipment types.
  NetWasm guests now save the concrete active record. They exchange all eleven
  tested snapshots. The checked-in guest and Owned11 exchange ten populated
  snapshots and the legacy empty equipment value. A compatible reference
  and an event replay plan are needed before promotion. Never downgrade by feeding an active equipment
  snapshot to that old reader. Rebuild equipment projections from complete
  event history in a separate store before switching. An old {} alone cannot
  distinguish a missing record from an active record or recover its fields.
* For reservations, approvals, user access and user directory, the NetWasm
  reader selects a concrete source-generated JSON type from the projector
  kind and existing $type field. Test coverage includes an initial and a
  populated state per kind. More transitions, malformed input handling, and
  metadata-dependent projections still require validation before rollout.
* Review the [NetWasm license and notices](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md)
  for the intended build and distribution model. The candidate contains no
  compiler package. No package publishing or hosted build access is enabled.

## Paired internal rehearsal

Use an isolated checkout at this revision to build a .NET 10 WASI fallback.
From its repository root run:

```sh
bash build/scripts/build-csharp-wasm.sh --rollback-reader
```

This mode publishes to a fresh artifacts/rollback-reader.* directory. It requires
the named component there and leaves the checked-in guest unchanged. Use the
printed absolute path below. Run the .NET 11 validation from a clean checkout
of the same revision. Separate checkouts avoid sharing Docker build intermediates
with host builds.

```sh
python3 benchmarks/netwasm/candidate.py --rollback-reader "$READER_PATH"
```

Supply only a trusted local component. The validation runs it. The unmodified
legacy binary is still pinned and must still fail rollback for exactly
EquipmentTypeProjector. A different discrepancy blocks staging. The fallback
must preserve all eleven populated snapshots from Owned11, and vice versa.
Its batch, query and replay results must match. Only the NetWasm guest has the
32 MiB linear budget. Both guests run 1,024,000 measured weather updates each.

The pair-<sha256> directory ID hashes the primary bytes followed by the fallback
bytes. The unsigned manifest identifies the two files by separate hashes.
Archive both with the manifest. Use only its rollback.module for fallback.
Keep the pair isolated from older guest deployments.

Before any rollout, stop equipment writes or capture an exact replay boundary.
Replay equipment creation and updates from a complete, ordered history in a
separate store. Check the IDs, quantities, final names and event positions.
Keep the original store untouched. If history is incomplete, stop migration.
An empty legacy snapshot cannot reconstruct a missing creation event. This
command tests fixtures and stages a local pair. It does not migrate data,
change a default, authorize deployment or publish a package.

## Offline transition and migration rehearsal

Use a trusted staged pair from the preceding procedure and its SHA-256
(primary bytes followed by fallback bytes) recorded independently at staging.
Do not derive trust from a downloaded directory name or manifest. The command
copies and checks both modules before execution. It needs the same shim,
Python 3.10+ and the .NET 11 runner SDK. Run from this directory.

```sh
python3 -m unittest test_candidate test_rehearse
python3 rehearse.py --pair "$PAIR" --pair-sha256 "$TRUSTED_PAIR_HASH" \
  --history equipment-example.json \
  --history-sha256 d055bd526aeb4fbb8edd9546eb0dd91f4fef0e1daf0396553a97879c8431f7fc \
  --output equipment-rehearsal.json
```

Omit all three history/output options for just the transition check. Each
guest starts each stream in a fresh store, resets and restores after every
step, then continues from that state. We compare every serialized state
between guests and pin the transcript of the G108 pair as a regression check.
Review the state sequences and registration list before updating the digest.
The static registration scan assumes the current DomainType.cs syntax.
21 paths cover 11 projectors, 17 polymorphic variants and 69 steps. Of 36
registered event names, 28 cause changes (61 steps). ReservationDetailsUpdated
leaves the draft unchanged. Seven item/loan events have no dedicated projector
here. We check only that they leave EquipmentTypeProjector unchanged. This
does not demonstrate decoding, all possible branches or domain correctness.

For an offline rehearsal use a complete, ordered UTF-8 JSON export in the
example schema. Obtain the SHA-256 of the exact export bytes independently
from the authoritative export process after reconciling source counts and
the last equipment position. A digest computed from an unverified input
cannot detect an upstream omission. Never start from legacy snapshots.
Use a single partition, only EquipmentTypeCreated and EquipmentTypeUpdated,
dense filtered sequence from 1, strictly increasing positive signed 64-bit
source positions (gaps allowed), count and last included position (through).
This conservative subset requires canonical lowercase nonzero UUIDs,
nonblank names, string descriptions, both at most 1024 UTF-8 bytes, positive
Int32 quantities and a per-reservation maximum within total stock.
Use small synthetic inputs only. The tool buffers up to 1000 events and
8 MiB of input and captures all states in memory. Each runner has a 180s timeout.

Compare count, through, both digests and the per-ID positions and counts
in the new file with the export. Each stateJson is the exact last guest
snapshot, checked at every step against an independent fold preserving
totalQuantity. Keep the output private. Creation requires hard links and
refuses existing paths. A failure requires investigation before retrying.
No import, concurrent-write handling or production cutover is implemented.
Only the validated fallback can read the populated equipment snapshots.

### Distribution checks still required

* Check the builder's entitlement under LICENSE.txt shipped with
  [NetWasm.Sdk 0.16.1](https://www.nuget.org/packages/NetWasm.Sdk/0.16.1)
  (sections 4–5, including contractor rules). The 30-day first-use evaluation
  excludes production and customer deliverables. Section 4.6 requires a
  non-government organization with fewer than 250 employees **and** annual
  revenue below USD 10 million, counting affiliates. Record the applicable
  grant or commercial coverage before production builds.
* Section 8 allows distribution of normal generated Wasm under the author's
  terms subject to separate component licenses. Offering the compiler or
  hosted builds to others requires separate written authorization. See the
  [upstream explanation](https://github.com/zion-sati/NetWasm/blob/main/docs/licensing.md).
* Review the [repository license](../../LICENSE), including redistribution
  of terms, modification notices and managed service limitations, or document
  separate rights. Inventory both final binaries, including linked .NET,
  WASI, injected runtime code and application dependencies. Preserve applicable
  license texts and third-party notices. SDK reference-pack notices under
  NetWasm.App.Ref/0.16.1/licenses/Microsoft.NETCore.App.Ref and the SDK's
  Mono.Cecil build-tool license alone cannot establish the linked inventory.
  No complete notice bundle or legal approval is asserted here.

## Install the local generator preview

Use a clean checkout and the pinned .NET 10 SDK. Pack the tool, then install
it from a private local feed. The [tool readme](Generator/README.md) describes
the prerequisites, input contract and standalone command.

```sh
dotnet pack Generator -c Release -o artifacts/feed
dotnet tool install Sekiban.Dcb.WasmRuntime.NetWasm.Tool --version 0.1.0-preview.1 --tool-path artifacts/tools --add-source "$PWD/artifacts/feed"
artifacts/tools/sekiban-netwasm Profiles/weather.json projection artifacts/first-build --build
python3 test_tool.py
```

test_tool.py uses only its freshly packed local tool feed, stages a standalone
stock domain outside the repository, builds a Wasm and exercises it in the
runner. Normal guest dependencies still require a cache or package sources.
No publication is performed. Existing G110 configs require explicit review
and "PayloadOnly": true. Unsupported direct access to event metadata, tags,
domain types or the safe window requires a different ABI. The guard accepts
direct Payload access and simple in-type forwarding to a unique helper. It
does not perform inter-assembly data flow analysis.

## Generate a projection guest

Run from benchmarks/netwasm with the SDKs pinned at the repo root and in
net11, wasm-tools, Python 3.9+ and the existing Wasmtime setup above.

```sh
python3 -m unittest test_generate test_candidate test_rehearse
python3 generate.py
# Set GEN to the new directory printed on the last line.
python3 verify_profiles.py "$GEN" "$PAIR/csharp-weather-netwasm.wasm"
dotnet Runner/bin/Release/net11.0/Runner.dll "$GEN/projection.wasm" 100
```

Use only trusted local source/config files and verified modules. PAIR is the
G108 directory verified in the rehearsal above. The verifier executes the
specified full guest and generated modules. It compares serialized weather
snapshots after create, update, delete and restore, tests actual batch and
query exports when selected, and checks tag replay in multi. The last command
warms up and then updates 256 records 1,024,000 times. Each sample includes
the host process RSS after serialization and guest linear memory in bytes.
Use run.measure(module, 100, True) for process peak RSS including compilation.

| --profile | Included behavior | WIT exports |
|---|---|---:|
| projection | Single multi-projector, apply one event, save and restore | 6 |
| batch | projection plus event array input | 7 |
| query | batch plus count and list queries | 9 |
| multi | query plus a selectable tag projector | 9 |

Omitting --profile builds all four. Each generated .NET 11 project and its
stripped core Wasm are under a new artifacts/profiles-* directory. Review the
generated Replay.g.cs, WIT and project there. The separate .NET 10 build tool
uses SDK Roslyn syntax trees before the WIT and JSON source generators run.
It emits direct dispatch and typed JSON metadata. The build checks the guest
restore graph for Microsoft.CodeAnalysis packages. The compiler tool is not
a guest dependency. No packaged default changes.

To try a different payload-only domain use
`python3 generate.py --config path/to/domain.json --profile projection`.
Start from [weather.json](Profiles/weather.json). Source is relative to the
configuration. Projection and Models are simple identifiers in the configured
namespace, each in a matching .cs file. Export is the name requested by the
host. Use a dedicated flat directory containing only the events to expose.
Direct, non-generic top-level declarations implementing IEventPayload by
simple or Sekiban.Dcb.Events-qualified name are included automatically.
Aliases, inherited implementations, nested namespaces, conditional source
and dependency inference are outside this syntax-based prototype. Review
the printed event list. Supply supporting source files explicitly in Models.
Unrecognized events fail. Only trusted, valid batch input is supported.
A batch may apply a prefix before an error. Discard a failed store.

The default calls GenerateInitialPayload and Project with empty tags and
placeholder metadata, domain and safe-window values. Choose only projections
that ignore these arguments. Owned defaults to false. Enable it only for a
domain declaring an in-place ApplyOwned(Event) with exclusive state ownership.
Each store accepts one instance and only one projector at a time.
For query and multi, provide a QueryAdapter source path relative to the config
implementing the query exports as in [WeatherQueries.cs](Profiles/WeatherQueries.cs).
For multi also supply TagProjector and its single concrete TagState. Its
empty wire value must be {}. Polymorphic restoration and metadata-dependent
domains require additional adapters. The supplied verifier targets weather.

The generated JSON context accepts camelCase and PascalCase input. The
verifier compares both with canonical camelCase states from G108, whose
event binder can trap on PascalCase. Direct batch checks cover both the
host's eventPayloadJson envelope and the reference sample's payloadJson.
