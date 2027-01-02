# Checking a projection against Lean

Normal builds do not need Lean. For verification install [elan](https://lean-lang.org/install/)
and the guest build tools listed in the parent README. The toolchain file pins Lean 4.37.1.
From the generated project root run:

```bash
bash formal/verify.sh
```

This builds the proofs with warnings treated as errors, checks that the transition
fixtures match the executable model, rebuilds the guest and runs it in Wasmtime.
Use `bash formal/verify.sh --built` only to check an existing module without rebuilding.
The command needs neither Docker nor a database. Only run trusted build inputs.

## What a failure means

- A Lean build failure means a definition or proof needs attention.
- `FIXTURE_DRIFT` means the JSON no longer matches the model. Review the diff.
  After an intentional change, run `cd formal && lake build --wfail && lake exe transitions > transitions.json`.
- `PROJECTION_MISMATCH` identifies the scenario, one-based event number (zero for
  initial state), event kind and path. `live` applies events to one instance.
  `restore` checks the previous snapshot in a fresh instance. `resumed` applies
  the next event there. Fix the guest or revisit the specification.

For example, changing subtraction to addition in either inventory guest produces
`PROJECTION_MISMATCH inventory/2 Dispatched live: quantity expected 6, got 14`.

## Extending the example

Edit `Model.lean` to change the domain, its invariants, event encoding and scenarios.
`Main.lean` computes expectations by folding events from the initial state.
`Program.cs` executes the compiled module. It compares the fields selected by
`observe` and requires an exact empty object for a missing tag.
Add scenarios at boundaries and for each new event. Keep the fixture under source control.

Lean proves theorems about the model. The replay checks a finite set of traces against
the built guest. This does not prove compiler correctness, all implementation paths,
command validation, concurrency, storage or multi-node behaviour.
