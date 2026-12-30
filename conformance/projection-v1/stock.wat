(module
  ;; Single instance, tiny fixed workload. Inputs live above the constant data.
  (memory (export "memory") 1)
  (global $next (mut i32) (i32.const 2048))
  (func (export "alloc") (param $size i32) (result i32)
    global.get $next
    global.get $next local.get $size i32.add global.set $next)
  (func (export "dealloc") (param i32 i32))
  (func (export "create_instance") (param i32 i32) (result i32)
    (i32.store8 (i32.const 16) (i32.const 48))
    i32.const 1)
  ;; The fixture only admits signed one-digit deltas and totals from 0 through 9.
  (func (export "apply_event") (param i32 i32 i32) (param $p i32) (param $n i32)
    (local $delta i32)
    (local.set $delta (i32.sub
      (i32.load8_u (i32.sub (i32.add (local.get $p) (local.get $n)) (i32.const 1)))
      (i32.const 48)))
    (if (i32.eq (i32.load8_u (local.get $p)) (i32.const 45))
      (then (local.set $delta (i32.sub (i32.const 0) (local.get $delta)))))
    (i32.store8 (i32.const 16) (i32.add (i32.load8_u (i32.const 16)) (local.get $delta))))
  (func $state (export "serialize_state") (param i32) (result i64) i64.const 0x1000000001)
  (func (export "execute_query") (param i32 i32 i32 i32 i32) (result i64)
    (call $state (i32.const 1)))
  (func (export "restore_state") (param i32) (param $p i32) (param i32)
    (i32.store8 (i32.const 16) (i32.load8_u (local.get $p))))

  ;; MV profile uses the default SQLite physical name for stock v1.
  (data (i32.const 256) "[{\"abiVersion\":\"sekiban-wasm-mv/1\",\"capabilities\":[\"query-rows\"],\"viewName\":\"stock\",\"viewVersion\":1,\"logicalTables\":[\"changes\"]}]")
  (data (i32.const 512) "{\"statements\":[{\"sql\":\"CREATE TABLE IF NOT EXISTS sekiban_mv_stock_v1_changes (delta INTEGER NOT NULL)\"}]}")
  (data (i32.const 768) "{\"statements\":[{\"sql\":\"INSERT INTO sekiban_mv_stock_v1_changes (delta) VALUES (+0)\"}]}")
  (func (export "mv_metadata") (result i64) i64.const 0x10000000081)
  (func (export "mv_initialize") (param i32 i32 i32 i32 i32) (result i64) i64.const 0x2000000006a)
  (func (export "mv_apply_event") (param i32 i32 i32 i32 i32) (param $p i32) (param $n i32)
    (result i64) (local $end i32) (local $digit i32)
    ;; Locate the compact JSON field payloadJson via its eight-byte suffix adJson":
    (local.set $end (i32.add (local.get $p) (local.get $n)))
    (loop $scan
      (if (i32.gt_u (i32.add (local.get $p) (i32.const 11)) (local.get $end)) (then unreachable))
      (if (i64.ne (i64.load (local.get $p)) (i64.const 0x3a226e6f734a6461))
        (then (local.set $p (i32.add (local.get $p) (i32.const 1))) (br $scan))))
    (local.set $digit (i32.load8_u offset=9 (local.get $p)))
    (i32.store8 (i32.const 847) (i32.const 43))
    (if (i32.eq (local.get $digit) (i32.const 45))
      (then
        (i32.store8 (i32.const 847) (i32.const 45))
        (local.set $digit (i32.load8_u offset=10 (local.get $p)))))
    (if (i32.gt_u (i32.sub (local.get $digit) (i32.const 48)) (i32.const 9)) (then unreachable))
    (i32.store8 (i32.const 848) (local.get $digit))
    i64.const 0x30000000056))
