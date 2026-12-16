using System.Text;
using System.Text.Json;
using Sekiban.Dcb.Common;
using Sekiban.Dcb.Domains;
using Sekiban.Dcb.Events;
using Sekiban.Dcb.MultiProjections;
using Sekiban.Dcb.Tags;

namespace Sekiban.Dcb.WasmRuntime;

/// <summary>
///     Manifest-backed multi-projector registry for the generic WASM runtime host.
///     Guest WASM modules own projection semantics; the host only needs version lookup
///     and opaque JSON payload (de)serialization for DCB 10.22 catch-up safe promotion.
/// </summary>
public sealed class ManifestMultiProjectorTypes : ICoreMultiProjectorTypes
{
    private readonly Dictionary<string, string> _projectorVersions;

    public ManifestMultiProjectorTypes(IEnumerable<(string ProjectorName, string ProjectorVersion)> projectors)
    {
        _projectorVersions = projectors
            .GroupBy(entry => entry.ProjectorName, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Last().ProjectorVersion,
                StringComparer.Ordinal);
    }

    public IMultiProjectionPayload Project(
        string multiProjectorName,
        IMultiProjectionPayload payload,
        Event ev,
        List<ITag> tags,
        DcbDomainTypes domainTypes,
        SortableUniqueId safeWindowThreshold) =>
        _projectorVersions.ContainsKey(multiProjectorName)
            ? payload
            : throw new Exception($"Projector not found: {multiProjectorName}");

    public string GetProjectorVersion(string multiProjectorName) =>
        _projectorVersions.TryGetValue(multiProjectorName, out var version)
            ? version
            : throw new Exception($"Projector not found: {multiProjectorName}");

    public IReadOnlyList<string> GetAllProjectorNames() => _projectorVersions.Keys.ToList();

    public Func<IMultiProjectionPayload> GetInitialPayloadGenerator(string multiProjectorName) =>
        _projectorVersions.ContainsKey(multiProjectorName)
            ? () => new WasmProjectionPayload(multiProjectorName, "{}")
            : throw new Exception($"Projector not found: {multiProjectorName}");

    public Type GetProjectorType(string multiProjectorName) =>
        _projectorVersions.ContainsKey(multiProjectorName)
            ? typeof(WasmProjectionPayload)
            : throw new Exception($"Projector not found: {multiProjectorName}");

    public IMultiProjectionPayload GenerateInitialPayload(string multiProjectorName) =>
        _projectorVersions.ContainsKey(multiProjectorName)
            ? new WasmProjectionPayload(multiProjectorName, "{}")
            : throw new Exception($"Projector not found: {multiProjectorName}");

    public IMultiProjectionPayload Deserialize(
        byte[] data,
        string multiProjectorName,
        JsonSerializerOptions jsonOptions)
    {
        if (!_projectorVersions.ContainsKey(multiProjectorName))
        {
            throw new Exception($"Projector not found: {multiProjectorName}");
        }

        return new WasmProjectionPayload(multiProjectorName, DecodeGuestStateJson(data));
    }

    public SerializationResult Serialize(
        string projectorName,
        DcbDomainTypes domainTypes,
        string safeWindowThreshold,
        IMultiProjectionPayload payload)
    {
        if (!_projectorVersions.ContainsKey(projectorName))
        {
            throw new Exception($"Projector not found: {projectorName}");
        }

        byte[] jsonBytes = payload is WasmProjectionPayload wasmPayload
            ? Encoding.UTF8.GetBytes(wasmPayload.StateJson)
            : Encoding.UTF8.GetBytes("{}");
        byte[] compressed = GzipCompression.Compress(jsonBytes);
        return new SerializationResult(compressed, jsonBytes.LongLength, compressed.LongLength);
    }

    public SerializationSizeInfo SerializeToStream(
        string projectorName,
        DcbDomainTypes domainTypes,
        string safeWindowThreshold,
        IMultiProjectionPayload payload,
        Stream destination)
    {
        var value = Serialize(projectorName, domainTypes, safeWindowThreshold, payload);

        if (value.Data is { Length: > 0 })
        {
            destination.Write(value.Data, 0, value.Data.Length);
        }

        return new SerializationSizeInfo(value.OriginalSizeBytes, value.CompressedSizeBytes);
    }

    public IMultiProjectionPayload Deserialize(
        string projectorName,
        DcbDomainTypes domainTypes,
        string safeWindowThreshold,
        byte[] data)
    {
        if (!_projectorVersions.ContainsKey(projectorName))
        {
            throw new Exception($"Projector not found: {projectorName}");
        }

        return new WasmProjectionPayload(projectorName, DecodeGuestStateJson(data));
    }

    public IMultiProjectionPayload DeserializeJson(
        string projectorName,
        string json,
        DcbDomainTypes domainTypes) =>
        Deserialize(
            projectorName,
            domainTypes,
            SortableUniqueId.MinValue.Value,
            Encoding.UTF8.GetBytes(json));

    public bool RegisterProjectorWithCustomSerialization<T>()
        where T : ICoreMultiProjectorWithCustomSerialization<T>, new() =>
        throw new NotSupportedException(
                "Manifest-backed WASM multi projectors do not support custom serialization registration.");

    private static string DecodeGuestStateJson(byte[] data)
    {
        byte[] jsonBytes = data.Length >= 2 && data[0] == 0x1f && data[1] == 0x8b
            ? GzipCompression.Decompress(data)
            : data;
        return Encoding.UTF8.GetString(jsonBytes);
    }
}
