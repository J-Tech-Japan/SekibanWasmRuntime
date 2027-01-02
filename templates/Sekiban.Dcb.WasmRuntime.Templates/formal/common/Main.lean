import Model
open Lean

-- Replay from the model's initial state. Never use recorded Wasm output as the oracle.
def trace (state : State) : List Event → List Json
  | [] => []
  | e :: es =>
    let next := step state e
    let (kind, payload) := wire e
    Json.mkObj [("kind", toJson kind), ("payload", payload),
                ("expected", observe next)] :: trace next es

def main : IO Unit := do
  let cases := scenarios.map fun (name, events) =>
    Json.mkObj [("id", toJson name), ("events", toJson (trace initial events))]
  IO.println (Json.mkObj [("projector", toJson projector), ("initial", observe initial),
                          ("cases", toJson cases)]).pretty
