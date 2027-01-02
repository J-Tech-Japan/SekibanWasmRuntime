import Lean.Data.Json
open Lean

-- Single forecast tag. A create event replaces the state, including after deletion.
structure Forecast where
  location : String
  deleted : Bool

abbrev State := Option Forecast
def initial : State := none
inductive Event where
  | created (location : String)
  | moved (location : String)
  | deleted

def step (s : State) : Event → State
  | .created l => some ⟨l, false⟩
  | .moved l => s.map fun f => { f with location := l }
  | .deleted => s.map fun f => { f with deleted := true }

theorem move_preserves_deletion (s : State) (l : String) :
    (step s (.moved l)).map Forecast.deleted = s.map Forecast.deleted := by
  cases s <;> rfl

theorem deletion_idempotent (s : State) :
    step (step s .deleted) .deleted = step s .deleted := by
  cases s <;> rfl

theorem missing_stays_missing (events : List Event)
    (h : ∀ l, Event.created l ∉ events) : events.foldl step initial = initial := by
  induction events with
  | nil => rfl
  | cons e es ih =>
    have rest := ih (fun l hl => h l (List.mem_cons_of_mem _ hl))
    cases e with
    | created l => exact False.elim (h l (by simp))
    | moved _ | deleted => exact rest

def projector := "WeatherForecastProjector"
def observe : State → Json
  | none => Json.mkObj []
  | some f => Json.mkObj [("location", toJson f.location), ("isDeleted", toJson f.deleted)]

def payload (xs : List (String × Json)) := Json.mkObj (("forecastId", toJson "f-1") :: xs)
def time := toJson "2027-01-01T00:00:00Z"
def wire : Event → String × Json
  | .created l => ("WeatherForecastCreated", payload [("location", toJson l),
      ("temperatureC", toJson 24), ("summary", toJson "Clear"), ("createdAt", time)])
  | .moved l => ("WeatherForecastLocationUpdated", payload [("newLocation", toJson l), ("updatedAt", time)])
  | .deleted => ("WeatherForecastDeleted", payload [("deletedAt", time)])

def scenarios : List (String × List Event) := [
  ("missing", [.moved "Tokyo", .deleted]),
  ("forecast", [.created "Kyoto", .moved "Osaka", .deleted, .deleted,
                .moved "Tokyo", .created "Kobe", .created "Nara"])]
