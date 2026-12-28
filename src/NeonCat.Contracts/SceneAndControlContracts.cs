using System.Text.Json.Serialization;

namespace NeonCat.Contracts;

/// <summary>
/// 纯语义场景与布局契约（由 Core 生成，由 Rendering 用 DirectWrite 完成物理像素排版；
/// Core 绝不持有任何 DirectWrite / COM / WinForms / System.Drawing 资源）。
/// </summary>
public enum PanelOrientation
{
    Vertical = 0,
    Horizontal = 1
}

public enum LabelVisibilityMode
{
    Auto = 0,
    Full = 1,
    Short = 2,
    Hidden = 3
}

public enum GaugeVisualMode
{
    Bar = 0,
    Ring300 = 1,
    Compact = 2,
    SparklineCard = 3
}

public enum TaskbarVisualStyle
{
    Clean = 0,
    GlassPill = 1,
    MiniSparkline = 2
}

public enum AlertSeverity
{
    Normal = 0,
    Warning = 1,
    Critical = 2
}

public readonly record struct IntPoint(int X, int Y);
public readonly record struct IntSize(int Width, int Height);
public readonly record struct IntRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public IntRect Inflate(int padX, int padY) =>
        new(X - padX, Y - padY, Width + padX * 2, Height + padY * 2);

    public bool Contains(IntRect other) =>
        !IsEmpty && !other.IsEmpty &&
        other.X >= X && other.Y >= Y &&
        other.Right <= Right && other.Bottom <= Bottom;

    public bool Intersects(IntRect other) =>
        !IsEmpty && !other.IsEmpty &&
        X < other.Right && Right > other.X &&
        Y < other.Bottom && Bottom > other.Y;
}

public sealed record SemanticMetricRow(
    string MetricId,
    string DeviceId,
    string DisplayLabel,
    string ShortLabel,
    string FallbackLabel,
    LabelVisibilityMode LabelVisibility,
    string FormattedValue,
    string Unit,
    double? NormalizedRatio,
    AlertSeverity Severity,
    SampleQuality Quality,
    IReadOnlyList<float>? SparklineSamples,
    IReadOnlyList<float>? Trend90sSamples,
    bool IsExpandedTrend,
    string? PreferredVisualStyle = null,
    string? BadgeText = null,
    string? ColorStateOverride = null,
    string? Row60sStats = null,
    string? DeviceScopedKey = null,
    string? QualityTag = null,
    string? CustomColorHex = null);

public sealed record SemanticMetricGroup(
    string GroupId,
    string Title,
    bool ShowHeader,
    IReadOnlyList<SemanticMetricRow> Rows);

public sealed record SemanticAlertBanner(
    string Message,
    AlertSeverity Severity,
    bool NewlyTriggered = false);

public sealed record SemanticSceneDocument(
    long SceneVersion,
    long MonotonicTimestampMs,
    string ThemeId,
    PanelOrientation Orientation,
    GaugeVisualMode GaugeMode,
    bool EnableBentoWhenWide,
    int TargetPanelWidthDip,
    string? HoveredCardId,
    IReadOnlyList<SemanticMetricGroup> Groups,
    IReadOnlyList<string> ActiveAlertBanners)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SemanticAlertBanner>? AlertBannerEntries { get; init; }
}

public sealed record TaskbarMetricSlot(
    string MetricId,
    string DisplayLabel,
    string ShortLabel,
    string FallbackLabel,
    LabelVisibilityMode LabelVisibility,
    string FormattedValue,
    double? NormalizedRatio,
    AlertSeverity Severity,
    IReadOnlyList<float>? MiniSparkline,
    string? Unit = null,
    string? DeviceId = null,
    string? CustomColorHex = null);

public sealed record TaskbarSceneDocument(
    long SceneVersion,
    long MonotonicTimestampMs,
    TaskbarVisualStyle Style,
    bool DarkSystemTheme,
    IReadOnlyList<TaskbarMetricSlot> Slots);

/// <summary>
/// Studio ↔ Desktop 普通权限控制 IPC 契约（单写入者：Desktop 为本机配置唯一写入者，Studio 带 baseRevision 提交）。
/// </summary>
public sealed record ControlConfigSnapshot(
    long ConfigRevision,
    string AppBuildId,
    string ActiveThemeId,
    string ActiveScenarioId,
    string PanelOrientation,
    bool TaskbarEnabled,
    string TaskbarStyle,
    bool LiveBackdropEnabled,
    bool WebHostEnabled,
    bool WebHostReadOnly,
    bool AdvancedSensorsEnabled,
    bool GameFpsEnabled,
    bool AutostartEnabled,
    string Language,
    string PortableConfigJson);

public sealed record ControlConfigPatchRequest(
    string RequestId,
    long BaseRevision,
    string? ActiveThemeId = null,
    string? ActiveScenarioId = null,
    string? PanelOrientation = null,
    bool? TaskbarEnabled = null,
    string? TaskbarStyle = null,
    bool? LiveBackdropEnabled = null,
    bool? WebHostEnabled = null,
    bool? WebHostReadOnly = null,
    bool? AdvancedSensorsEnabled = null,
    bool? GameFpsEnabled = null,
    bool? AutostartEnabled = null,
    string? Language = null,
    string? PortableConfigJson = null,
    string? MonitorDeviceId = null,
    string? DockEdge = null);

public sealed record ControlConfigPatchResult(
    string RequestId,
    bool Accepted,
    long NewRevision,
    string? ErrorCode,
    string? ConflictSummary);

public sealed record WebMonitorMetricItem(
    string MetricId,
    string DeviceId,
    string DisplayLabel,
    string FormattedValue,
    string Unit,
    double? NormalizedRatio,
    int StatusLevel,
    string? QualityTag = null,
    bool IsPlugin = false,
    string? BadgeText = null);

public sealed record WebMonitorGroupSnapshot(
    string GroupId,
    string Title,
    int Order,
    bool IsPluginGroup,
    IReadOnlyList<WebMonitorMetricItem> Items);

/// <summary>
/// WebHost ↔ Desktop 独立受限监控 IPC 契约（WebHost 严禁直连配置存储或 SensorHost）。
/// </summary>
public sealed record WebMonitorPublicSnapshot(
    long SequenceId,
    long MonotonicTimestampMs,
    string ThemeFamily,
    string AccentHex,
    string BgHex,
    string TextHex,
    IReadOnlyList<MetricSample> Samples,
    IReadOnlyList<string> ActiveScenarioNames,
    string CurrentScenarioName,
    IReadOnlyList<string> AvailableThemeIds,
    string CurrentThemeId,
    string? CardBgHex = null,
    string? BorderHex = null,
    string? StatusSafeHex = null,
    string? StatusWarnHex = null,
    string? StatusCritHex = null,
    string? HostIp = null,
    long? UptimeSeconds = null,
    string? Language = null,
    IReadOnlyList<WebMonitorGroupSnapshot>? Groups = null,
    string? AccentSecondaryHex = null);

public sealed record WebRemoteActionRequest(
    string RequestId,
    string Action,
    string TargetId);

public sealed record WebRemoteActionResult(
    string RequestId,
    bool Ok,
    string? ErrorCode);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false,
    UseStringEnumConverter = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(SemanticAlertBanner))]
[JsonSerializable(typeof(SemanticSceneDocument))]
[JsonSerializable(typeof(TaskbarSceneDocument))]
[JsonSerializable(typeof(ControlConfigSnapshot))]
[JsonSerializable(typeof(ControlConfigPatchRequest))]
[JsonSerializable(typeof(ControlConfigPatchResult))]
[JsonSerializable(typeof(WebMonitorMetricItem))]
[JsonSerializable(typeof(WebMonitorGroupSnapshot))]
[JsonSerializable(typeof(WebMonitorPublicSnapshot))]
[JsonSerializable(typeof(WebRemoteActionRequest))]
[JsonSerializable(typeof(WebRemoteActionResult))]
public sealed partial class NeonCatSceneAndControlJsonContext : JsonSerializerContext
{
}
