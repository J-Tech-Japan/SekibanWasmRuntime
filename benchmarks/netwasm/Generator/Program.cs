using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Run before WIT and System.Text.Json source generation. Nothing references this assembly at runtime.
try
{
    Generate(args);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static void Generate(string[] args)
{
    const string usage = "Usage: sekiban-netwasm domain.json profile new-directory [--build] [--compiler netwasm|dotnet|csharpc]";
    if (args.Length < 3) throw new ArgumentException(usage);
    string? selected = null;
    var build = false;
    for (int i = 3; i < args.Length; i++)
    {
        if (args[i] == "--build" && !build) build = true;
        else if (args[i] == "--compiler" && selected == null && i + 1 < args.Length)
            selected = args[++i];
        else throw new ArgumentException(usage);
    }
    var compiler = selected ?? "netwasm";
    if (compiler is not ("netwasm" or "dotnet" or "csharpc"))
        throw new ArgumentException(usage);
    var direct = compiler != "netwasm";
    if (direct && args[1] != "projection")
        throw new ArgumentException($"{compiler} supports the projection profile only. Use netwasm for {args[1]}.");
    var config = JsonSerializer.Deserialize<Domain>(File.ReadAllText(args[0]),
        new JsonSerializerOptions { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })
        ?? throw new ArgumentException("Missing configuration");
    if (!config.PayloadOnly)
        throw new InvalidOperationException("Set PayloadOnly to true only after reviewing event and context dependencies.");
    var level = Array.IndexOf(new[] { "projection", "batch", "query", "multi" }, args[1]);
    if (level < 0) throw new ArgumentException("Unknown profile");
    var root = Path.GetDirectoryName(Path.GetFullPath(args[0]))!;
    var templates = Path.Combine(AppContext.BaseDirectory, "Templates");
    var domain = Path.GetFullPath(config.Source, root);
    var output = Path.GetFullPath(args[2]);
    if (Directory.Exists(output)) throw new IOException("Use a fresh output directory");

    static string Id(string value) => SyntaxFacts.IsValidIdentifier(value) &&
        SyntaxFacts.GetKeywordKind(value) == SyntaxKind.None ? value : throw new ArgumentException($"Invalid identifier {value}");

    var projection = Id(config.Projection);
    var wire = Id(config.Export);
    var ns = string.Join(".", config.Namespace.Split('.').Select(Id));
    var events = new SortedSet<string>(StringComparer.Ordinal);
    var sources = new HashSet<string>();
    void Include(string name)
    {
        var file = Path.Combine(domain, Id(name) + ".cs");
        if (!File.Exists(file)) throw new FileNotFoundException(file);
        sources.Add(file);
    }
    Include(projection);
    PayloadOnly.Check(Path.Combine(domain, projection + ".cs"), projection, config.Owned);
    foreach (var model in config.Models) Include(model);

    // Direct declarations in a trusted, flat event directory. No assembly or reflection in the guest.
    foreach (var file in Directory.GetFiles(domain, "*.cs").Order(StringComparer.Ordinal))
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
        var unit = tree.GetCompilationUnitRoot();
        foreach (var type in unit.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            if (type.BaseList?.Types.Any(t => t.Type.ToString() is "IEventPayload" or "Sekiban.Dcb.Events.IEventPayload") != true)
                continue;
            var name = Id(type.Identifier.ValueText);
            if (unit.ContainsDiagnostics || type.Parent is not BaseNamespaceDeclarationSyntax parent ||
                parent.Name.ToString() != ns || type.TypeParameterList != null || !events.Add(name))
                throw new InvalidOperationException($"Unsupported or duplicate event {name}");
            sources.Add(file);
        }
    }
    if (events.Count == 0) throw new InvalidOperationException("No direct IEventPayload declarations");
    var types = events.Append(projection).ToList();
    var tag = "";
    var init = "";
    var apply = "";
    var save = "";
    var restore = "";
    if (level >= 3)
    {
        var projector = Id(config.TagProjector);
        var state = Id(config.TagState);
        if (projector == wire) throw new ArgumentException("Ambiguous projector name");
        Include(projector);
        PayloadOnly.Check(Path.Combine(domain, projector + ".cs"), projector, false, tag: true);
        Include(state);
        types.Add(state);
        tag = "private static ITagStatePayload? tag;";
        init = $$"""
            if (name == "{{projector}}")
            {
                tag = new EmptyTagStatePayload();
                active = true;
                return 1;
            }
            """;
        apply = $"if (tag != null) {{ tag = {projector}.Project(tag, ev); return; }}";
        save = $$"""
            if (tag != null)
                return Write(tag is {{state}} value
                    ? JsonSerializer.SerializeToUtf8Bytes(value, GuestJson.Default.{{state}})
                    : "{}"u8.ToArray());
            """;
        restore = $$"""
            if (tag != null)
            {
                tag = json == "{}" ? new EmptyTagStatePayload()
                    : JsonSerializer.Deserialize(json, GuestJson.Default.{{state}}) ?? throw new InvalidOperationException();
                return;
            }
            """;
    }
    var annotations = string.Join("\n", types.Select(t => $"[JsonSerializable(typeof({t}))]"));
    var dispatch = string.Join("\n            ", events.Select(t =>
        $"nameof({t}) => JsonSerializer.Deserialize(json, GuestJson.Default.{t}),"));
    var update = config.Owned
        ? "state!.ApplyOwned(ev);"
        : $"state = {projection}.Project(state!, ev, [], null!, default!);";
    string Export(string name) => direct
        ? $"[UnmanagedCallersOnly(EntryPoint = \"{name}\")] public static"
        : "public static partial";
    var source = $$"""
    #nullable enable
    using System.Runtime.InteropServices;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using Sekiban.Dcb.Events;
    using Sekiban.Dcb.Tags;
    using {{ns}};
    namespace Probe;

    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true)]
    {{annotations}}
    internal partial class GuestJson : JsonSerializerContext { }

    public static partial class ReplayExports
    {
        private static {{projection}}? state;
        {{tag}}
        private static bool active;
        private static string Read(int ptr, int size) =>
            Marshal.PtrToStringUTF8((IntPtr)ptr, size) ?? throw new InvalidOperationException();
        {{Export("alloc")}} int Alloc(int size) => (int)Marshal.AllocHGlobal(size);
        {{Export("dealloc")}} void Dealloc(int ptr, int size) => Marshal.FreeHGlobal((IntPtr)ptr);
        private static long Write(byte[] bytes)
        {
            var ptr = (int)Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, (IntPtr)ptr, bytes.Length);
            return ((long)ptr << 32) | (uint)bytes.Length;
        }
        private static void Check(int id)
        {
            if (!active || id != 1) throw new InvalidOperationException();
        }
        {{Export("create_instance")}} int CreateInstance(int ptr, int size)
        {
            var name = Read(ptr, size);
            if (active) return -1;
            {{init}}
            if (name != "{{wire}}") return -1;
            state = {{projection}}.GenerateInitialPayload();
            active = true;
            return 1;
        }
        {{Export("apply_event")}} void ApplyEvent(int id, int k, int kl, int v, int vl)
        {
            Check(id);
            Apply(Read(k, kl), Read(v, vl));
        }
        private static void Apply(string kind, string json)
        {
            IEventPayload? payload = kind switch
            {
                {{dispatch}}
                _ => throw new InvalidOperationException("Unknown event")
            };
            if (payload == null) throw new InvalidOperationException("Null event");
            var ev = new Event(payload, "", kind, Guid.Empty, new EventMetadata("", kind, "wasm"), []);
            {{apply}}
            {{update}}
        }
        {{Export("serialize_state")}} long SerializeState(int id)
        {
            Check(id);
            {{save}}
            return Write(JsonSerializer.SerializeToUtf8Bytes(state!, GuestJson.Default.{{projection}}));
        }
        {{Export("restore_state")}} void RestoreState(int id, int ptr, int size)
        {
            Check(id);
            var json = Read(ptr, size);
            {{restore}}
            state = JsonSerializer.Deserialize(json, GuestJson.Default.{{projection}}) ?? throw new InvalidOperationException();
        }
    }
    """;

    Directory.CreateDirectory(output);
    var project = XDocument.Load(Path.Combine(templates, "Guest.xml"));
    if (direct)
    {
        var sdk = compiler == "dotnet" ? "Microsoft.NET.Sdk.WebAssembly" : "Microsoft.NET.Sdk";
        var dependencies = project.Descendants("PackageReference").ToArray();
        project = XDocument.Parse($"""
            <Project Sdk="{sdk}">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <OutputType>Library</OutputType>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
            </Project>
            """);
        project.Root!.Add(new XElement("ItemGroup", dependencies));
        if (compiler == "dotnet")
        {
            File.Copy(Path.Combine(templates, "Reactor.props"), Path.Combine(output, "Reactor.props"));
            project.Root!.Add(new XElement("Import", new XAttribute("Project", "Reactor.props")));
        }
    }
    else
    {
        var wit = File.ReadAllLines(Path.Combine(templates, "replay.wit"))
            .Where(line => level >= 1 || !line.Contains("apply-events-batch"))
            .Where(line => level >= 2 || !line.Contains("execute-"));
        Directory.CreateDirectory(Path.Combine(output, "wit"));
        File.WriteAllLines(Path.Combine(output, "wit/replay.wit"), wit);
    }
    File.WriteAllText(Path.Combine(output, "Replay.g.cs"), source);
    if (level >= 1) File.Copy(Path.Combine(templates, "Batch.cs"), Path.Combine(output, "Batch.cs"));
    if (level >= 2) sources.Add(Path.GetFullPath(config.QueryAdapter, root));
    project.Root!.Add(new XElement("ItemGroup", sources.Order(StringComparer.Ordinal).Select(path =>
        new XElement("Compile", new XAttribute("Include", Path.GetRelativePath(output, path))))));
    project.Save(Path.Combine(output, "Generated.csproj"));
    Console.WriteLine($"{args[1]} {wire} [{string.Join(", ", events)}]");

    File.Copy(Path.Combine(templates, "global.json"), Path.Combine(output, "global.json"));
    if (build)
    {
        GuestBuilder.Publish(output, level, compiler);
        if (level == 0)
        {
            const string module = "projection.wasm";
            var manifest = new
            {
                defaultModulePath = module,
                eventTypes = events,
                projectors = new[] { new { projectorName = wire, modulePath = module } }
            };
            File.WriteAllText(Path.Combine(output, "sekiban-manifest.json"), JsonSerializer.Serialize(manifest));
        }
    }
}

internal sealed record Domain(string Source, string Namespace, string Projection, string Export,
    string[] Models, string QueryAdapter, string TagProjector, string TagState, bool Owned = false, bool PayloadOnly = false);
