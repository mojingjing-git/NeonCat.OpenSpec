using System.Text.Json.Serialization;

namespace NeonCat.Contracts;

public enum SampleQuality
{
    Good = 0,
    Stale = 1,
    Missing = 2,
    Error = 3
}

public enum MetricAvailability
{
    Available = 0,
    Unavailable = 1,
    PermissionDenied = 2,
    SkippedSleepingDevice = 3,
    Unsupported = 4,
    AmbiguousDeviceMatch = 5,
    Error = 6
}

public enum SensorCapabilityKind
{
    BaselineUserMode = 0,
    AdvancedHardwareSensors = 1,
    GameFpsEtw = 2,
    NetworkTrafficEtw = 3
}

public sealed record MetricSample(
    string MetricId,
    string DeviceId,
    string Source,
    double? Value,
    string? Unit,
    SampleQuality Quality,
    MetricAvailability Availability,
    string? Reason,
    long MonotonicTimestampMs);

public sealed record DeviceDescriptor(
    string DeviceId,
    string Kind,
    string Name,
    string Vendor,
    uint VendorId,
    uint DeviceIdHex,
    string? AdapterLuid,
    int? PciBus,
    int? PciDevice,
    int? PciFunction,
    bool IsDiscrete,
    double? DedicatedVramMiB,
    string PowerState);

public sealed record TelemetryBatch(
    long SequenceId,
    long MonotonicTimestampMs,
    IReadOnlyList<DeviceDescriptor> Devices,
    IReadOnlyList<MetricSample> Samples);

/// <summary>
/// 独立冻结的跨版本生命周期控制契约（LifecycleProtocol.v1）。
/// 仅限同用户同会话内使用，严禁包含任意程序路径、启动参数或安装指令。
/// </summary>
public sealed record LifecycleIdentity(
    string Role,
    string AppBuildId,
    int LifecycleProtocolMajor,
    int ControlProtocolMajor,
    int ControlProtocolMinor,
    int ProcessId,
    long StartedUtcUnixMs);

public sealed record LifecycleShutdownRequest(
    string ReasonCode,
    int GraceTimeoutMs,
    string RequestId);

public sealed record LifecycleShutdownStatus(
    string RequestId,
    string State,
    bool ConfigFlushed,
    string? Detail);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(MetricSample))]
[JsonSerializable(typeof(DeviceDescriptor))]
[JsonSerializable(typeof(TelemetryBatch))]
[JsonSerializable(typeof(LifecycleIdentity))]
[JsonSerializable(typeof(LifecycleShutdownRequest))]
[JsonSerializable(typeof(LifecycleShutdownStatus))]
public sealed partial class NeonCatContractsJsonContext : JsonSerializerContext
{
}
