"""Lower the Blood C ABI to Sekiban's scalar projection ABI."""
import re
import subprocess
import sys

wat = subprocess.check_output(["wasm-tools", "print", sys.argv[1]], text=True).rstrip()
fn = dict(re.findall(r'\(export "([^"]+)" \(func (\d+)\)\)', wat))
assert wat.endswith(")")
# Blood expects an alignment. The host expects the packed ptr/length and frees
# exactly that length, so copy the bounded i32 JSON snapshot out of scratch.
wat = wat[:-1] + f"""
(export "_initialize" (func {fn['__wasm_call_ctors']}))
(export "dealloc" (func {fn['blood_free']}))
(func $allocate (export "alloc") (param i32) (result i32)
  (local $p i32)
  local.get 0 i32.const 16 call {fn['blood_alloc']} local.tee $p
  i32.eqz if unreachable end local.get $p)
(func (export "create_instance") (param i32 i32) (result i32)
  (local $s i32)
  i32.const 4 call $allocate local.tee $s i32.const 0 i32.store local.get $s)
(func (export "serialize_state") (param i32) (result i64)
  (local $tmp i32) (local $n i32) (local $p i32)
  local.get 0 i32.const 32 call $allocate local.tee $tmp
  i32.const 32 call {fn['write_snapshot']} local.tee $n
  i32.const 32 i32.gt_u if unreachable end
  local.get $n call $allocate local.tee $p local.get $tmp local.get $n memory.copy
  local.get $tmp i32.const 32 call {fn['blood_free']}
  local.get $p i64.extend_i32_u i64.const 32 i64.shl
  local.get $n i64.extend_i32_u i64.or))
"""
subprocess.run(["wasm-tools", "parse", "-o", sys.argv[2]], input=wat, text=True, check=True)
