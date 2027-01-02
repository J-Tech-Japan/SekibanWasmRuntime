import Lean.Data.Json
open Lean

abbrev State := Int
def initial : State := 0

inductive Event where
  | received (quantity : Int)
  | dispatched (quantity : Int)

def step (q : State) : Event → State
  | .received n => q + n
  | .dispatched n => q - n

theorem dispatch_undoes_receipt (q n : Int) :
    step (step q (.received n)) (.dispatched n) = q := by
  simp [step]

theorem dispatch_within_stock (q n : Int) (h : n ≤ q) :
    0 ≤ step q (.dispatched n) := by
  simp [step, h]

-- Replaying a suffix after a checkpoint gives the same total.
theorem checkpoint (q : State) (xs ys : List Event) :
    (xs ++ ys).foldl step q = ys.foldl step (xs.foldl step q) := by
  exact List.foldl_append

def projector := "StockProjection"
def observe (q : State) := Json.mkObj [("quantity", toJson q)]
def wire : Event → String × Json
  | .received n => ("Received", observe n)
  | .dispatched n => ("Dispatched", observe n)

-- The actual guest uses signed i32. Keep every intermediate total in range.
def scenarios : List (String × List Event) := [
  ("inventory", [.received 10, .dispatched 4, .received 1, .dispatched 7]),
  ("signed", [.dispatched 1, .received 0, .received 1, .received (-2), .dispatched (-2)]),
  ("bounds", [.received 2147483647, .dispatched 2147483647,
              .received (-2147483648), .dispatched (-2147483648)])]
