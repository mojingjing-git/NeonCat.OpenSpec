using System.Text.Json;
using System.Text.Json.Serialization;
using NeonCat.Contracts;

namespace NeonCat.Protocol;

/// <summary>
/// 冻结的 LifecycleProtocol.v1 线缆信封（严格禁止未映射字段、路径/参数注入与非法原因码）。
/// </summary>
public static class LifecycleProtocolConstants
{
    public const int Major = 1;
    public const int MaxFrameBytes = 8 * 1024;
    public const int MaxJsonDepth = 6;

    public static readonly HashSet<string> AllowedReasonCodes = new(StringComparer.Ordinal)
    {
        "steam_update_handoff",
        "launcher_restart",
        "user_exit",
        "version_mismatch_upgrade"
    };
}

public enum LifecycleOperation
{
    GetIdentity = 0,
    PrepareShutdown = 1,
    Shutdown = 2,
    GetShutdownStatus = 3
}

public sealed record LifecyclePipeRequest(
    int ProtocolMajor,
    string RequestId,
    LifecycleOperation Operation,
    LifecycleShutdownRequest? ShutdownPayload = null);

public sealed record LifecyclePipeResponse(
    int ProtocolMajor,
    string RequestId,
    bool Ok,
    string? ErrorCode,
    LifecycleIdentity? Identity = null,
    LifecycleShutdownStatus? ShutdownStatus = null);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false,
    UseStringEnumConverter = true,
    MaxDepth = LifecycleProtocolConstants.MaxJsonDepth,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(LifecyclePipeRequest))]
[JsonSerializable(typeof(LifecyclePipeResponse))]
public sealed partial class LifecycleProtocolJsonContext : JsonSerializerContext
{
}

public static class SensorProtocolValidator
{
    public static bool TryValidateRequest(SensorPipeRequest? req, out string? errorCode)
    {
        if (req is null)
        {
            errorCode = "NULL_REQUEST";
            return false;
        }

        if (req.ProtocolMajor != SensorProtocolConstants.ProtocolMajor)
        {
            errorCode = "PROTOCOL_VERSION_MISMATCH";
            return false;
        }

        if (string.IsNullOrWhiteSpace(req.RequestId) || req.RequestId.Length > 64)
        {
            errorCode = "INVALID_REQUEST_ID";
            return false;
        }

        if (!Enum.IsDefined(req.Operation))
        {
            errorCode = "OPERATION_NOT_ALLOWED";
            return false;
        }

        if (req.MetricIds is not null)
        {
            if (req.MetricIds.Count > SensorProtocolConstants.MaxSubscribedMetrics)
            {
                errorCode = "METRIC_QUOTA_EXCEEDED";
                return false;
            }

            foreach (string id in req.MetricIds)
            {
                if (string.IsNullOrWhiteSpace(id) || id.Length > 96)
                {
                    errorCode = "INVALID_METRIC_ID";
                    return false;
                }
            }
        }

        if (req.Operation == SensorPipeOperation.Subscribe)
        {
            if (req.MetricIds is null || req.MetricIds.Count == 0)
            {
                errorCode = "EMPTY_METRIC_LIST";
                return false;
            }

            if (!TryValidateSubscribeInterval(req.RequestedIntervalMs, out errorCode))
            {
                return false;
            }
        }

        errorCode = null;
        return true;
    }

    public static bool TryValidateSubscribeInterval(int? requestedIntervalMs, out string? errorCode)
    {
        if (requestedIntervalMs.HasValue &&
            (requestedIntervalMs.Value < SensorProtocolConstants.MinSubscribeIntervalMs ||
             requestedIntervalMs.Value > SensorProtocolConstants.MaxSubscribeIntervalMs))
        {
            errorCode = "INVALID_SUBSCRIBE_INTERVAL";
            return false;
        }

        errorCode = null;
        return true;
    }

    public static bool TryValidateNetworkExclusionConfig(NetworkExclusionConfigDto? config, out string? errorCode)
    {
        if (config is null)
        {
            errorCode = "MISSING_NETWORK_EXCLUSION_CONFIG";
            return false;
        }

        if (config.Rules is { Count: > 512 })
        {
            errorCode = "NETWORK_EXCLUSION_RULE_QUOTA_EXCEEDED";
            return false;
        }

        if (config.TargetInterfaceIndex is < 0)
        {
            errorCode = "INVALID_TARGET_INTERFACE_INDEX";
            return false;
        }

        bool hasRules = config.Rules is { Count: > 0 };
        bool hasToken = !string.IsNullOrWhiteSpace(config.ReuseRuleToken);

        if (config.Enabled)
        {
            if (hasRules == hasToken)
            {
                errorCode = "INVALID_NETWORK_EXCLUSION_CONFIG";
                return false;
            }
        }
        else if (hasToken)
        {
            errorCode = "INVALID_NETWORK_EXCLUSION_CONFIG";
            return false;
        }

        errorCode = null;
        return true;
    }

    public static bool TryValidateLifecycleRequest(LifecyclePipeRequest? req, out string? errorCode)
    {
        if (req is null)
        {
            errorCode = "NULL_REQUEST";
            return false;
        }

        if (req.ProtocolMajor != LifecycleProtocolConstants.Major)
        {
            errorCode = "LIFECYCLE_VERSION_MISMATCH";
            return false;
        }

        if (string.IsNullOrWhiteSpace(req.RequestId) || req.RequestId.Length > 64)
        {
            errorCode = "INVALID_REQUEST_ID";
            return false;
        }

        if (!Enum.IsDefined(req.Operation))
        {
            errorCode = "LIFECYCLE_OPERATION_NOT_ALLOWED";
            return false;
        }

        if (req.Operation is LifecycleOperation.PrepareShutdown or LifecycleOperation.Shutdown)
        {
            if (req.ShutdownPayload is null ||
                !LifecycleProtocolConstants.AllowedReasonCodes.Contains(req.ShutdownPayload.ReasonCode))
            {
                errorCode = "INVALID_SHUTDOWN_REASON";
                return false;
            }

            if (req.ShutdownPayload.GraceTimeoutMs is < 1 or > 60_000)
            {
                errorCode = "INVALID_SHUTDOWN_TIMEOUT";
                return false;
            }

            if (string.IsNullOrWhiteSpace(req.ShutdownPayload.RequestId) || req.ShutdownPayload.RequestId.Length > 64)
            {
                errorCode = "INVALID_SHUTDOWN_REQUEST_ID";
                return false;
            }
        }

        errorCode = null;
        return true;
    }
}
