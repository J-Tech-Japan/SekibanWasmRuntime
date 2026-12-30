use serde::{Deserialize, Serialize};
use std::{ptr, slice};

#[derive(Serialize, Deserialize)]
pub struct Stock {
    quantity: i32,
}

fn into_guest(bytes: Box<[u8]>) -> *mut u8 {
    Box::into_raw(bytes) as *mut u8
}

#[no_mangle]
pub extern "C" fn alloc(n: usize) -> *mut u8 {
    into_guest(vec![0; n].into_boxed_slice())
}

// The host owns each returned byte buffer until dealloc(ptr, original_length).
#[no_mangle]
pub unsafe extern "C" fn dealloc(p: *mut u8, n: usize) {
    drop(Box::from_raw(ptr::slice_from_raw_parts_mut(p, n)));
}

#[no_mangle]
pub extern "C" fn create_instance(_: usize, _: usize) -> *mut Stock {
    Box::into_raw(Box::new(Stock { quantity: 0 }))
}

unsafe fn read(p: *const u8, n: usize) -> Stock {
    serde_json::from_slice(slice::from_raw_parts(p, n)).unwrap()
}

#[no_mangle]
pub unsafe extern "C" fn apply_event(
    s: *mut Stock,
    k: *const u8,
    kl: usize,
    p: *const u8,
    n: usize,
) {
    let q = read(p, n).quantity;
    match slice::from_raw_parts(k, kl) {
        b"Received" => (*s).quantity += q,
        b"Dispatched" => (*s).quantity -= q,
        _ => panic!(),
    }
}

#[no_mangle]
pub unsafe extern "C" fn serialize_state(s: *const Stock) -> u64 {
    let buf = serde_json::to_vec(&*s).unwrap().into_boxed_slice();
    let n = buf.len();
    ((into_guest(buf) as u64) << 32) | n as u64
}

#[no_mangle]
pub unsafe extern "C" fn restore_state(s: *mut Stock, p: *const u8, n: usize) {
    *s = read(p, n);
}
