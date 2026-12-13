// Adapted from J-Tech-Japan/wasmtime-dotnet 0cf5593, src/Linker.cs (Apache-2.0).
// Register the extracted guest's imports through the public Linker API.
using System.Diagnostics;
using System.Security.Cryptography;
using global::Wasmtime;

namespace Sekiban.Dcb.WasmRuntime.Wasmtime;

internal sealed class Preview2Imports(Linker linker)
{
    private const int WasiPreview2StdinHandle = 1;
    private const int WasiPreview2StdoutHandle = 2;
    private const int WasiPreview2StderrHandle = 3;
    private const int WasiPreview2PollableHandle = 1;
    private static readonly string[] WasiPreview2Versions = new[] { "0.2.6", "0.2.0" };

    private void DefineWasiPreview1AdapterStubs()
    {
        linker.DefineFunction(
            "wasi_snapshot_preview1",
            "adapter_close_badfd",
            (Caller caller, int fd) => 8);

        linker.DefineFunction(
            "wasi_snapshot_preview1",
            "adapter_open_badfd",
            (Caller caller, int fd) => 8);
    }

    /// <summary>
    /// Defines common WASI preview2 resource-drop stubs as no-ops.
    /// </summary>
    /// <remarks>
    /// These are useful when running extracted core modules from components.
    /// </remarks>
    private void DefineWasiPreview2ResourceDropStubs()
    {
        foreach (var version in WasiPreview2Versions)
        {
            DefineResourceDropStub(GetVersionedModule("wasi:io/error", version), "error");
            DefineResourceDropStub(GetVersionedModule("wasi:io/poll", version), "pollable");
            DefineResourceDropStub(GetVersionedModule("wasi:io/streams", version), "input-stream");
            DefineResourceDropStub(GetVersionedModule("wasi:io/streams", version), "output-stream");
            DefineResourceDropStub(GetVersionedModule("wasi:cli/terminal-input", version), "terminal-input");
            DefineResourceDropStub(GetVersionedModule("wasi:cli/terminal-output", version), "terminal-output");
            DefineResourceDropStub(GetVersionedModule("wasi:filesystem/types", version), "descriptor");
            DefineResourceDropStub(GetVersionedModule("wasi:filesystem/types", version), "directory-entry-stream");
            DefineResourceDropStub(GetVersionedModule("wasi:sockets/udp", version), "udp-socket");
            DefineResourceDropStub(GetVersionedModule("wasi:sockets/udp", version), "incoming-datagram-stream");
            DefineResourceDropStub(GetVersionedModule("wasi:sockets/udp", version), "outgoing-datagram-stream");
            DefineResourceDropStub(GetVersionedModule("wasi:sockets/tcp", version), "tcp-socket");
        }
    }

    /// <summary>
    /// Defines preview2 terminal getter stubs that return "none".
    /// </summary>
    /// <remarks>
    /// Extracted core modules lower these imports to an out-pointer for an optional resource handle.
    /// Returning "none" avoids requiring terminal support while still allowing execution.
    /// </remarks>
    private void DefineWasiPreview2TerminalStubs()
    {
        foreach (var version in WasiPreview2Versions)
        {
            DefineOptionalResourceGetterStub(GetVersionedModule("wasi:cli/terminal-stdin", version), "get-terminal-stdin");
            DefineOptionalResourceGetterStub(GetVersionedModule("wasi:cli/terminal-stdout", version), "get-terminal-stdout");
            DefineOptionalResourceGetterStub(GetVersionedModule("wasi:cli/terminal-stderr", version), "get-terminal-stderr");
        }
    }

    /// <summary>
    /// Defines preview2 CLI/environment stubs used by extracted core modules.
    /// </summary>
    private void DefineWasiPreview2CliStubs()
    {
        foreach (var version in WasiPreview2Versions)
        {
            DefineEmptyListGetterStub(GetVersionedModule("wasi:cli/environment", version), "get-environment");
            linker.DefineFunction(
                GetVersionedModule("wasi:cli/exit", version),
                "exit",
                (Caller caller, int exitStateAddress) =>
                {
                    throw new InvalidOperationException(
                        "The WebAssembly component requested process exit via WASI preview2.");
                });

            linker.DefineFunction(GetVersionedModule("wasi:cli/stdin", version), "get-stdin", (Caller caller) => WasiPreview2StdinHandle);
            linker.DefineFunction(GetVersionedModule("wasi:cli/stdout", version), "get-stdout", (Caller caller) => WasiPreview2StdoutHandle);
            linker.DefineFunction(GetVersionedModule("wasi:cli/stderr", version), "get-stderr", (Caller caller) => WasiPreview2StderrHandle);
        }
    }

    /// <summary>
    /// Defines preview2 clock stubs backed by host time.
    /// </summary>
    private void DefineWasiPreview2ClockStubs()
    {
        foreach (var version in WasiPreview2Versions)
        {
            linker.DefineFunction(
                GetVersionedModule("wasi:clocks/monotonic-clock", version),
                "now",
                (Caller caller) =>
                    (long)(Stopwatch.GetTimestamp() * (1_000_000_000d / Stopwatch.Frequency)));

            linker.DefineFunction(
                GetVersionedModule("wasi:clocks/monotonic-clock", version),
                "subscribe-instant",
                (Caller caller, long when) => WasiPreview2PollableHandle);

            linker.DefineFunction(
                GetVersionedModule("wasi:clocks/monotonic-clock", version),
                "subscribe-duration",
                (Caller caller, long duration) => WasiPreview2PollableHandle);

            linker.DefineFunction(
                GetVersionedModule("wasi:clocks/wall-clock", version),
                "now",
                (Caller caller, int resultAddress) =>
                {
                    var now = DateTimeOffset.UtcNow;
                    var memory = GetCallerMemory(caller);
                    var seconds = now.ToUnixTimeSeconds();
                    var nanoseconds = (int)((now.Ticks % TimeSpan.TicksPerSecond) * 100);
                    memory.WriteInt64(resultAddress, seconds);
                    memory.WriteInt32(resultAddress + 8, nanoseconds);
                });
        }
    }

    /// <summary>
    /// Defines preview2 stream and poll stubs that provide inert handles and empty reads/writes.
    /// </summary>
    private void DefineWasiPreview2StreamStubs()
    {
        foreach (var version in WasiPreview2Versions)
        {
            linker.DefineFunction(
                GetVersionedModule("wasi:io/poll", version),
                "[method]pollable.block",
                (Caller caller, int pollableHandle) => { });

            linker.DefineFunction(
                GetVersionedModule("wasi:io/poll", version),
                "poll",
                (Caller caller, int pollablesAddress, int pollablesLength, int resultAddress) =>
                {
                    var memory = GetCallerMemory(caller);
                    if (pollablesLength <= 0)
                    {
                        WriteListResult(memory, resultAddress, 0, 0);
                        return;
                    }

                    int pointer = AllocateGuestBuffer(caller, pollablesLength * sizeof(int));
                    for (int index = 0; index < pollablesLength; index++)
                    {
                        memory.WriteInt32(pointer + (index * sizeof(int)), index);
                    }

                    WriteListResult(memory, resultAddress, pointer, pollablesLength);
                });

            linker.DefineFunction(
                GetVersionedModule("wasi:io/streams", version),
                "[method]input-stream.blocking-read",
                (Caller caller, int streamHandle, long maxBytes, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });

            linker.DefineFunction(
                GetVersionedModule("wasi:io/streams", version),
                "[method]input-stream.subscribe",
                (Caller caller, int streamHandle) => WasiPreview2PollableHandle);

            linker.DefineFunction(
                GetVersionedModule("wasi:io/streams", version),
                "[method]output-stream.check-write",
                (Caller caller, int streamHandle, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });

            linker.DefineFunction(
                GetVersionedModule("wasi:io/streams", version),
                "[method]output-stream.write",
                (Caller caller, int streamHandle, int bufferAddress, int bufferLength, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });

            linker.DefineFunction(
                GetVersionedModule("wasi:io/streams", version),
                "[method]output-stream.blocking-flush",
                (Caller caller, int streamHandle, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });

            linker.DefineFunction(
                GetVersionedModule("wasi:io/streams", version),
                "[method]output-stream.subscribe",
                (Caller caller, int streamHandle) => WasiPreview2PollableHandle);
        }
    }

    /// <summary>
    /// Defines preview2 filesystem stubs for the extracted .NET core module.
    /// </summary>
    private void DefineWasiPreview2FilesystemStubs()
    {
        foreach (var version in WasiPreview2Versions)
        {
            DefineEmptyListGetterStub(GetVersionedModule("wasi:filesystem/preopens", version), "get-directories");

            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.read-via-stream",
                (Caller caller, int descriptorHandle, long offset, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.write-via-stream",
                (Caller caller, int descriptorHandle, long offset, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.append-via-stream",
                (Caller caller, int descriptorHandle, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.advise",
                (Caller caller, int descriptorHandle, long offset, long length, int advice, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.get-flags",
                (Caller caller, int descriptorHandle, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.set-size",
                (Caller caller, int descriptorHandle, long size, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.read",
                (Caller caller, int descriptorHandle, long length, long offset, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.read-directory",
                (Caller caller, int descriptorHandle, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.stat",
                (Caller caller, int descriptorHandle, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.stat-at",
                (Caller caller, int descriptorHandle, int pathAddress, int pathLength, int flags, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.open-at",
                (Caller caller, int descriptorHandle, int pathAddress, int pathLength, int openFlags, int descriptorFlags, int pathFlags, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.readlink-at",
                (Caller caller, int descriptorHandle, int pathAddress, int pathLength, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.unlink-file-at",
                (Caller caller, int descriptorHandle, int pathAddress, int pathLength, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.metadata-hash",
                (Caller caller, int descriptorHandle, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]descriptor.metadata-hash-at",
                (Caller caller, int descriptorHandle, int pathAddress, int pathLength, int flags, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
            linker.DefineFunction(
                GetVersionedModule("wasi:filesystem/types", version),
                "[method]directory-entry-stream.read-directory-entry",
                (Caller caller, int streamHandle, int resultAddress) =>
                {
                    ZeroGuestMemory(caller, resultAddress, 16);
                });
        }
    }

    /// <summary>
    /// Defines preview2 random stubs backed by host randomness.
    /// </summary>
    private void DefineWasiPreview2RandomStubs()
    {
        foreach (var version in WasiPreview2Versions)
        {
            linker.DefineFunction(
                GetVersionedModule("wasi:random/random", version),
                "get-random-bytes",
                (Caller caller, long byteCount, int resultAddress) =>
                {
                    if (byteCount < 0 || byteCount > int.MaxValue)
                    {
                        throw new ArgumentOutOfRangeException(nameof(byteCount));
                    }

                    var memory = GetCallerMemory(caller);
                    var length = (int)byteCount;
                    if (length == 0)
                    {
                        WriteListResult(memory, resultAddress, 0, 0);
                        return;
                    }

                    var pointer = AllocateGuestBuffer(caller, length);
                    var randomBytes = new byte[length];
                    using var randomNumberGenerator = RandomNumberGenerator.Create();
                    randomNumberGenerator.GetBytes(randomBytes);
                    randomBytes.CopyTo(memory.GetSpan(pointer, length));
                    WriteListResult(memory, resultAddress, pointer, length);
                });
        }
    }

    /// <summary>
    /// Defines preview2 socket stubs required by extracted .NET core modules.
    /// </summary>
    private void DefineWasiPreview2SocketStubs()
    {
        foreach (var version in WasiPreview2Versions)
        {
            linker.DefineFunction(
                GetVersionedModule("wasi:sockets/tcp", version),
                "[method]tcp-socket.finish-connect",
                (Caller caller, int socketHandle, int resultAddress) =>
                {
                    // Canonical ABI lowers result<(input-stream, output-stream), error-code>
                    // to an out-parameter. Zeroed memory represents inert success handles.
                    ZeroGuestMemory(caller, resultAddress, 24);
                });
        }
    }

    private static string GetVersionedModule(string moduleBase, string version)
    {
        return $"{moduleBase}@{version}";
    }

    /// <summary>
    /// Defines both preview1 adapter stubs and preview2 resource-drop stubs.
    /// </summary>
    internal void DefineWasiPreview2Stubs()
    {
        DefineWasiPreview1AdapterStubs();
        DefineWasiPreview2ResourceDropStubs();
        DefineWasiPreview2TerminalStubs();
        DefineWasiPreview2CliStubs();
        DefineWasiPreview2ClockStubs();
        DefineWasiPreview2StreamStubs();
        DefineWasiPreview2FilesystemStubs();
        DefineWasiPreview2RandomStubs();
        DefineWasiPreview2SocketStubs();
    }

    private void DefineResourceDropStub(string module, string resourceName)
    {
        if (module is null)
        {
            throw new ArgumentNullException(nameof(module));
        }

        if (resourceName is null)
        {
            throw new ArgumentNullException(nameof(resourceName));
        }

        linker.DefineFunction(
            module,
            $"[resource-drop]{resourceName}",
            (Caller caller, int handle) => { });
    }

    private void DefineOptionalResourceGetterStub(string module, string name)
    {
        if (module is null)
        {
            throw new ArgumentNullException(nameof(module));
        }

        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        linker.DefineFunction(
            module,
            name,
            (Caller caller, int resultAddress) =>
            {
                var memory = caller.GetMemory("memory");
                if (memory is null)
                {
                    throw new InvalidOperationException("The caller does not export a memory named 'memory'.");
                }

                memory.WriteByte(resultAddress, 0);
                memory.WriteInt32(resultAddress + 4, 0);
            });
    }

    private void DefineEmptyListGetterStub(string module, string name)
    {
        if (module is null)
        {
            throw new ArgumentNullException(nameof(module));
        }

        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        linker.DefineFunction(
            module,
            name,
            (Caller caller, int resultAddress) =>
            {
                var memory = GetCallerMemory(caller);
                WriteListResult(memory, resultAddress, 0, 0);
            });
    }

    private static Memory GetCallerMemory(Caller caller)
    {
        var memory = caller.GetMemory("memory");
        if (memory is null)
        {
            throw new InvalidOperationException("The caller does not export a memory named 'memory'.");
        }

        return memory;
    }

    private static void ZeroGuestMemory(Caller caller, int address, int bytes)
    {
        var memory = GetCallerMemory(caller);
        memory.GetSpan(address, bytes).Clear();
    }

    private static void WriteListResult(Memory memory, int resultAddress, int pointer, int length)
    {
        memory.WriteInt32(resultAddress, pointer);
        memory.WriteInt32(resultAddress + 4, length);
    }

    private static int AllocateGuestBuffer(Caller caller, int size)
    {
        if (size <= 0)
        {
            return 0;
        }

        var alloc = caller.GetFunction("alloc")?.WrapFunc<int, int>();
        if (alloc is null)
        {
            throw new InvalidOperationException("The caller does not export an 'alloc' function.");
        }

        var pointer = alloc(size);
        if (pointer == 0)
        {
            throw new InvalidOperationException("The guest allocator returned a null pointer.");
        }

        return pointer;
    }
}
