using System.Text.Json.Serialization;

namespace NeonCat.ThemeSchema;

public enum ShaderFamily
{
    LiquidGlass = 0,
    CyberHud = 1,
    VaporSynth = 2,
    NixieBrass = 3,
    CrtTerminal = 4,
    FrostedMinimal = 5,
    Thermal = 6,
    NeonSign = 7,
    SegmentLcd = 8,
    EInk = 9,
    FluentMica = 10,
    Glitch = 11,
    HoloChrome = 12,
    AutoCluster = 13,
    Blueprint = 14,
    InkWash = 15,
    Neumorphic = 16
}

public enum BackdropMode
{
    None = 0,
    Procedural = 1,
    Wallpaper = 2,
    Live = 3
}

public enum ThemeParameterKind
{
    Float = 0,
    Int = 1,
    Bool = 2,
    Enum = 3,
    ColorHex = 4,
    String = 5
}

public sealed record ThemeParameterSpec(
    string Key,
    string Group,
    ThemeParameterKind Kind,
    double? Min,
    double? Max,
    double? Step,
    double? DefaultNumber,
    bool? DefaultBool,
    string? DefaultString,
    IReadOnlyList<string>? AllowedValues,
    IReadOnlyList<ShaderFamily>? ApplicableFamilies);

public sealed record ThemeMetadata(
    string SchemaVersion,
    string Id,
    string Name,
    string Author,
    string Version,
    string? Description);

public sealed record ThemeDocument(
    ThemeMetadata Meta,
    ShaderFamily Family,
    BackdropMode BackdropMode,
    Dictionary<string, double> Numbers,
    Dictionary<string, bool> Flags,
    Dictionary<string, string> Strings,
    Dictionary<string, string>? Extensions = null);

public sealed record ThemeValidationIssue(
    string Code,
    string Path,
    string Message,
    bool IsError);

public sealed record ThemeValidationResult(
    bool IsValid,
    int ComputedSafeOverscanPxX,
    int ComputedSafeOverscanPxY,
    IReadOnlyList<ThemeValidationIssue> Issues);

public sealed record ThemeSchemaExport(
    string SchemaVersion,
    int ParameterCount,
    int MaxOverscanPxBudget,
    IReadOnlyList<ThemeParameterSpec> Parameters);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true,
    MaxDepth = 10,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(ThemeParameterSpec))]
[JsonSerializable(typeof(ThemeMetadata))]
[JsonSerializable(typeof(ThemeDocument))]
[JsonSerializable(typeof(ThemeValidationIssue))]
[JsonSerializable(typeof(ThemeValidationResult))]
[JsonSerializable(typeof(ThemeSchemaExport))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class ThemeSchemaJsonContext : JsonSerializerContext
{
}
