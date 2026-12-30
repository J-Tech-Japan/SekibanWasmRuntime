package main

import (
	"encoding/json"
	"unsafe"
)

type Stock struct {
	Quantity int32 `json:"quantity"`
}

var state Stock
var buffers = map[*byte][]byte{}

func keep(b []byte) *byte {
	p := &b[0]
	buffers[p] = b
	return p
}

//export alloc
func alloc(n uint32) *byte { return keep(make([]byte, n)) }

//export dealloc
func dealloc(p *byte, n uint32) { delete(buffers, p) }

//export create_instance
func createInstance(p *byte, n uint32) uint32 { state = Stock{}; return 1 }

func read(p *byte, n uint32) Stock {
	var s Stock
	if err := json.Unmarshal(unsafe.Slice(p, n), &s); err != nil {
		panic(err)
	}
	return s
}

//export apply_event
func applyEvent(id uint32, k *byte, kl uint32, p *byte, n uint32) {
	q := read(p, n).Quantity
	switch string(unsafe.Slice(k, kl)) {
	case "Received":
		state.Quantity += q
	case "Dispatched":
		state.Quantity -= q
	default:
		panic("unknown event")
	}
}

//export serialize_state
func serializeState(id uint32) uint64 {
	b, err := json.Marshal(state)
	if err != nil {
		panic(err)
	}
	return uint64(uintptr(unsafe.Pointer(keep(b))))<<32 | uint64(len(b))
}

//export restore_state
func restoreState(id uint32, p *byte, n uint32) { state = read(p, n) }

func main() {}
