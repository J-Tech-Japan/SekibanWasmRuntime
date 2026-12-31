using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class GuestBuilder
{
    // Same scalar ABI as run.adapt. Keep this independent of the Python checkout.
    public static void Publish(string directory, int level, string compiler)
    {
        var publish = Path.Combine(directory, "publish");
        if (compiler != "netwasm")
        {
            var module = Path.Combine(directory, "Generated.wasm");
            if (compiler == "csharpc")
                Run(directory, "csharpc", "--target", "wasm32-wasip1", "--nativelib", "-O3",
                    "Generated.csproj", "-o", module);
            else
            {
                Run(directory, "dotnet", "publish", "Generated.csproj", "-c", "Release");
                module = Path.Combine(directory, "bin", "Release", "reactor", "Generated.wasm");
                if (!File.Exists(module))
                    throw new InvalidOperationException("No WASI reactor. Install the .NET 11 wasi-experimental workload and set WASI_SDK_PATH to WASI SDK 33.");
            }
            StripAndValidate(directory, module);
            return;
        }
        Run(directory, "dotnet", "publish", "Generated.csproj", "-c", "Release", "-o", publish);
        using var assets = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "obj/project.assets.json")));
        if (assets.RootElement.GetProperty("libraries").EnumerateObject().Any(x =>
            x.Name.StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Roslyn dependency in guest");
        var wat = Path.Combine(publish, "adapted.wat");
        Run(directory, "wasm-tools", "print", Path.Combine(publish, "Generated.wasm"), "-o", wat);
        var source = File.ReadAllText(wat).TrimEnd();
        if (!source.EndsWith(')') || !source.Contains("\"cm32p2_memory\"") ||
            !source.Contains("\"cm32p2_initialize\""))
            throw new InvalidOperationException("Unsupported NetWasm module layout");
        var functions = Regex.Matches(source, "\\(export \"cm32p2\\|\\|([^\"]+)\" \\(func (\\d+)\\)\\)")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var text = new StringBuilder(source[..^1]
            .Replace("(export \"cm32p2_memory\"", "(export \"memory\"")
            .Replace("(export \"cm32p2_initialize\"", "(export \"_initialize\""));
        Wrap("alloc", 1, "i32");
        Wrap("dealloc", 2);
        Wrap("create-instance", 2, "i32");
        Wrap("apply-event", 5);
        Wrap("serialize-state", 1, "i64");
        Wrap("restore-state", 3);
        if (level >= 1) Wrap("apply-events-batch", 3, "i32");
        if (level >= 2)
        {
            Wrap("execute-query", 5, "i64");
            Wrap("execute-list-query", 5, "i64");
        }
        File.WriteAllText(wat, text.Append(')').ToString());
        var adapted = Path.Combine(publish, "adapted.wasm");
        Run(directory, "wasm-tools", "parse", wat, "-o", adapted);
        StripAndValidate(directory, adapted);

        void Wrap(string name, int count, string? result = null)
        {
            text.Append($"(func (export \"{name.Replace('-', '_')}\")");
            for (var i = 0; i < count; i++) text.Append(" (param i32)");
            if (result != null) text.Append($" (result {result}) (local {result})");
            for (var i = 0; i < count; i++) text.Append($" local.get {i}");
            text.Append($" call {functions[name]}");
            if (result != null) text.Append($" local.tee {count}");
            text.Append($" call {functions[name + "_post"]}");
            if (result != null) text.Append($" local.get {count}");
            text.AppendLine(")");
        }
    }

    private static void StripAndValidate(string directory, string module)
    {
        var stripped = Path.Combine(directory, "stripped.wasm");
        Run(directory, "wasm-tools", "strip", "--all", module, "-o", stripped);
        Run(directory, "wasm-tools", "validate", stripped);
        var output = Path.Combine(directory, "projection.wasm");
        File.Move(stripped, output);
        Console.WriteLine(output);
    }

    private static void Run(string directory, string command, params string[] args)
    {
        var start = new ProcessStartInfo(command) { WorkingDirectory = directory, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var child = Process.Start(start) ?? throw new InvalidOperationException(command);
        child.WaitForExit();
        if (child.ExitCode != 0) throw new InvalidOperationException($"{command} exited with {child.ExitCode}");
    }
}
