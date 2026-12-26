using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using NeonCat.Contracts;

namespace NeonCat.Protocol;

/// <summary>
/// NeonCat.OpenSensors.v1 公开只读命名管道协议常量与受限白名单操作。
/// </summary>
public static class SensorProtocolConstants
{
    public const string OfficialPipeName = "NeonCat.OpenSensors.v1";
    public const string DevPipeName = "NeonCat.OpenSensors.Dev.v1";
    public const int ProtocolMajor = 1;
    public const int ProtocolMinor = 1;

    /// <summary>单帧最大载荷（64 KiB），防内存放大攻击。</summary>
    public const int MaxFrameBytes = 64 * 1024;

    /// <summary>目录分页响应载荷安全预算（48 KiB），留足 64 KiB 帧封顶余量。</summary>
    public const int MaxCatalogPageBytes = 48 * 1024;

    /// <summary>单页最多返回的扁平传感器条目数。</summary>
    public const int MaxCatalogPageEntries = 64;

    /// <summary>JSON 最大嵌套深度硬限。</summary>
    public const int MaxJsonDepth = 8;

    /// <summary>单次订阅允许的最大指标数量。</summary>
    public const int MaxSubscribedMetrics = 256;

    /// <summary>订阅轮询间隔合法下限（毫秒）。</summary>
    public const int MinSubscribeIntervalMs = 250;

    /// <summary>订阅轮询间隔合法上限（毫秒）。</summary>
    public const int MaxSubscribeIntervalMs = 10_000;
}

/// <summary>
/// 严格限定的白名单协议操作，禁止任何任意地址、驱动、路径或进程启动操作。
/// </summary>
public enum SensorPipeOperation
{
    Hello = 0,
    GetCapabilities = 1,
    Subscribe = 2,
    GetDiagnostics = 3,
    Unsubscribe = 4,
    GetCatalogPage = 5,
    RequestRescan = 6,
    ConfigureNetworkExclusion = 7
}

public sealed record SensorProbePolicyDto(
    bool AllowWakeDiscreteGpu = false,
    string? ControllerProbeMode = null,
    IReadOnlyList<string>? ControllerExclusions = null,
    IReadOnlyDictionary<string, string>? PreferredSensors = null,
    IReadOnlyList<string>? ActiveSubsystems = null,
    string? DiskProbeMode = null,
    bool ExcludeUsbStorage = true);

public sealed record SensorCatalogEntry(
    string HardwareId,
    string? ParentHardwareId,
    string HardwareName,
    string HardwareType,
    string SensorId,
    string SensorName,
    string SensorType,
    double? Value,
    double? MaxValue,
    string Unit);

public sealed record SensorCatalogPage(
    long CatalogVersion,
    int Offset,
    int TotalEntries,
    bool HasMore,
    IReadOnlyList<SensorCatalogEntry> Entries);

public sealed record NetworkExclusionConfigDto(
    bool Enabled,
    IReadOnlyList<string>? Rules = null,
    int? TargetInterfaceIndex = null,
    string? ReuseRuleToken = null);

public sealed record NetworkExclusionStatusDto(
    string State,
    string? Detail,
    long ExcludedRxBytesDelta,
    long ExcludedTxBytesDelta,
    long EventsProcessed,
    long EventsLost,
    int ActiveRuleCount,
    string? ActiveRuleToken = null);

public sealed record SensorPipeRequest(
    int ProtocolMajor,
    int ProtocolMinor,
    string RequestId,
    SensorPipeOperation Operation,
    IReadOnlyList<string>? MetricIds = null,
    int? RequestedIntervalMs = null,
    SensorProbePolicyDto? ProbePolicy = null,
    int? CatalogPageOffset = null,
    int? CatalogPageLimit = null,
    NetworkExclusionConfigDto? NetworkExclusionConfig = null);

public sealed record SensorCapabilityDescriptor(
    SensorCapabilityKind Kind,
    bool AuthorizedByHost,
    bool Available,
    string StatusCode,
    IReadOnlyList<string> ProvidedMetricIds);

public sealed record SensorHostDiagnosticSummary(
    string ServiceVersion,
    string HostIdentityMode,
    bool DriverPresent,
    bool EtwFpsAuthorized,
    int ActiveSubscribers,
    bool IdleSleeping,
    long UptimeSeconds,
    long ProgressSeq = 0,
    long SamplingDurationMs = 0,
    long MaxSampleAgeMs = 0,
    string? PawnIoVersion = null,
    bool PawnIoVersionSupported = true,
    string? FpsBackend = null,
    long CatalogVersion = 0);

public sealed record SensorPipeResponse(
    int ProtocolMajor,
    int ProtocolMinor,
    string RequestId,
    bool Ok,
    string? ErrorCode,
    IReadOnlyList<SensorCapabilityDescriptor>? Capabilities = null,
    TelemetryBatch? Batch = null,
    SensorHostDiagnosticSummary? Diagnostics = null,
    SensorCatalogPage? CatalogPage = null,
    bool? RescanAccepted = null,
    NetworkExclusionStatusDto? NetworkExclusionStatus = null,
    bool SupportsNetworkExclusionToken = false);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false,
    UseStringEnumConverter = true,
    MaxDepth = SensorProtocolConstants.MaxJsonDepth)]
[JsonSerializable(typeof(SensorPipeRequest))]
[JsonSerializable(typeof(SensorPipeResponse))]
[JsonSerializable(typeof(SensorCapabilityDescriptor))]
[JsonSerializable(typeof(SensorHostDiagnosticSummary))]
[JsonSerializable(typeof(SensorProbePolicyDto))]
[JsonSerializable(typeof(SensorCatalogEntry))]
[JsonSerializable(typeof(SensorCatalogPage))]
[JsonSerializable(typeof(NetworkExclusionConfigDto))]
[JsonSerializable(typeof(NetworkExclusionStatusDto))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class SensorProtocolJsonContext : JsonSerializerContext
{
}

public static class LengthPrefixedFrameCodec
{
    public static async ValueTask WriteFrameAsync<T>(
        Stream stream,
        T message,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo,
        CancellationToken ct)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message, typeInfo);
        if (payload.Length == 0 || payload.Length > SensorProtocolConstants.MaxFrameBytes)
        {
            throw new InvalidDataException($"Frame size {payload.Length} exceeds limit {SensorProtocolConstants.MaxFrameBytes}.");
        }

        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, ct).ConfigureAwait(false);
        await stream.WriteAsync(payload, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async ValueTask<T?> ReadFrameAsync<T>(
        Stream stream,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo,
        CancellationToken ct) where T : class
    {
        byte[] header = new byte[4];
        int headerRead = await ReadExactAsync(stream, header, ct).ConfigureAwait(false);
        if (headerRead == 0)
        {
            return null;
        }

        if (headerRead < 4)
        {
            throw new EndOfStreamException("Incomplete frame header.");
        }

        int len = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (len <= 0 || len > SensorProtocolConstants.MaxFrameBytes)
        {
            throw new InvalidDataException($"Rejected frame length {len} (limit {SensorProtocolConstants.MaxFrameBytes}).");
        }

        byte[] payload = new byte[len];
        int bodyRead = await ReadExactAsync(stream, payload, ct).ConfigureAwait(false);
        if (bodyRead < len)
        {
            throw new EndOfStreamException("Truncated frame payload.");
        }

        return JsonSerializer.Deserialize(payload, typeInfo);
    }

    private static async ValueTask<int> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (n == 0)
            {
                return total;
            }
            total += n;
        }
        return total;
    }
}
