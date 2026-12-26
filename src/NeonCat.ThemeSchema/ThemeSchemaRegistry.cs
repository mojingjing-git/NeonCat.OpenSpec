using System.Text.Json;
using System.Text.RegularExpressions;

namespace NeonCat.ThemeSchema;

/// <summary>
/// 显式公开主题参数注册表（97 项强类型参数、零反射、100% NativeAOT 兼容）。
/// </summary>
public static partial class ThemeSchemaRegistry
{
    public const string CurrentSchemaVersion = "1.0.0";
    public const int MaxJsonBytes = 256 * 1024;
    public const int MaxOverscanDipBudget = 128;
    public const int MaxOverscanPxBudget = MaxOverscanDipBudget;
    public const int MaxExtensionEntries = 64;
    public const int MaxExtensionKeyLength = 64;
    public const int MaxExtensionValueLength = 256;

    private static readonly IReadOnlyList<ThemeParameterSpec> AllParameters = BuildCatalog();
    private static readonly Dictionary<string, ThemeParameterSpec> ByKey = AllParameters.ToDictionary(p => p.Key, StringComparer.Ordinal);

    public static IReadOnlyList<ThemeParameterSpec> Parameters => AllParameters;

    public static ThemeSchemaExport ExportSchema() =>
        new(CurrentSchemaVersion, AllParameters.Count, MaxOverscanPxBudget, AllParameters);

    public static ThemeDocument CreateDefaultTemplate(ShaderFamily family, string id = "custom-theme", string name = "NeonCat Custom")
    {
        var numbers = new Dictionary<string, double>(StringComparer.Ordinal);
        var flags = new Dictionary<string, bool>(StringComparer.Ordinal);
        var strings = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (ThemeParameterSpec p in AllParameters)
        {
            switch (p.Kind)
            {
                case ThemeParameterKind.Float:
                case ThemeParameterKind.Int:
                    if (p.DefaultNumber.HasValue) numbers[p.Key] = p.DefaultNumber.Value;
                    break;
                case ThemeParameterKind.Bool:
                    if (p.DefaultBool.HasValue) flags[p.Key] = p.DefaultBool.Value;
                    break;
                case ThemeParameterKind.Enum:
                case ThemeParameterKind.ColorHex:
                case ThemeParameterKind.String:
                    if (p.DefaultString is not null) strings[p.Key] = p.DefaultString;
                    break;
            }
        }

        BackdropMode defaultBackdrop = family switch
        {
            ShaderFamily.LiquidGlass => BackdropMode.Wallpaper,
            ShaderFamily.FrostedMinimal => BackdropMode.Wallpaper,
            ShaderFamily.FluentMica => BackdropMode.Wallpaper,
            >= ShaderFamily.Thermal => BackdropMode.None,
            _ => BackdropMode.Procedural
        };

        return new ThemeDocument(
            new ThemeMetadata(CurrentSchemaVersion, id, name, "NeonCat User", "1.0.0", "Declarative NeonCat GPU theme"),
            family,
            defaultBackdrop,
            numbers,
            flags,
            strings);
    }

    public static BackdropMode ResolveBackdropMode(ThemeDocument doc) =>
        doc.BackdropMode == BackdropMode.None &&
        doc.Strings is not null && doc.Strings.TryGetValue("surface.visualPreset", out string? preset) &&
        string.Equals(preset, "nebulaAurora", StringComparison.Ordinal)
            ? BackdropMode.Procedural
            : doc.BackdropMode;

    /// <summary>按 96 DPI 参考坐标计算逻辑边距，物理边距由实际表面尺寸和 DPI 决定。</summary>
    public static (int OverscanX, int OverscanY) ComputeSafeOverscanDip(ThemeDocument doc) =>
        KawaseSupportCalculator.ComputeSchemaSafeOverscanDip(doc);

    /// <summary>兼容公开的 96 DPI 参考像素接口。</summary>
    public static (int OverscanX, int OverscanY) ComputeSafeOverscanPx(ThemeDocument doc) =>
        ComputeSafeOverscanDip(doc);

    public static ThemeValidationResult ValidateJson(ReadOnlySpan<byte> utf8Json)
    {
        var issues = new List<ThemeValidationIssue>();
        if (utf8Json.Length == 0 || utf8Json.Length > MaxJsonBytes)
        {
            issues.Add(new ThemeValidationIssue("SIZE_LIMIT", "$", $"Theme JSON length {utf8Json.Length} exceeds limit {MaxJsonBytes}.", true));
            return new ThemeValidationResult(false, 0, 0, issues);
        }

        // 先检测重复 JSON 属性名与深度限制
        try
        {
            CheckDuplicateKeys(utf8Json, issues);
        }
        catch (JsonException ex)
        {
            issues.Add(new ThemeValidationIssue("JSON_SYNTAX", "$", ex.Message, true));
            return new ThemeValidationResult(false, 0, 0, issues);
        }

        ThemeDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize(utf8Json, ThemeSchemaJsonContext.Default.ThemeDocument);
        }
        catch (JsonException ex)
        {
            issues.Add(new ThemeValidationIssue("DESERIALIZE_ERROR", "$", ex.Message, true));
            return new ThemeValidationResult(false, 0, 0, issues);
        }

        if (doc is null)
        {
            issues.Add(new ThemeValidationIssue("NULL_DOCUMENT", "$", "Theme JSON deserialized to null.", true));
            return new ThemeValidationResult(false, 0, 0, issues);
        }

        return ValidateDocument(doc, issues);
    }

    public static ThemeValidationResult ValidateDocument(ThemeDocument doc, List<ThemeValidationIssue>? existingIssues = null)
    {
        var issues = existingIssues ?? new List<ThemeValidationIssue>();

        if (doc.Meta is null || string.IsNullOrWhiteSpace(doc.Meta.SchemaVersion) || !SupportedSchemaVersionRegex().IsMatch(doc.Meta.SchemaVersion))
        {
            issues.Add(new ThemeValidationIssue("INVALID_SCHEMA_VERSION", "$.meta.schemaVersion", "SchemaVersion must be a major-1 semantic version (e.g. 1.0.0).", true));
        }

        if (doc.Meta is null || string.IsNullOrWhiteSpace(doc.Meta.Id) || !SafeIdRegex().IsMatch(doc.Meta.Id))
        {
            issues.Add(new ThemeValidationIssue("INVALID_META_ID", "$.meta.id", "Theme id must match ^[a-zA-Z0-9][a-zA-Z0-9._-]{1,63}$.", true));
        }

        if (doc.Meta is null || string.IsNullOrWhiteSpace(doc.Meta.Name) || doc.Meta.Name.Length > 80 || ContainsControlChar(doc.Meta.Name))
        {
            issues.Add(new ThemeValidationIssue("INVALID_META_NAME", "$.meta.name", "Theme name is required, <= 80 chars, and must not contain control characters.", true));
        }

        if (doc.Meta is null || string.IsNullOrWhiteSpace(doc.Meta.Author) || doc.Meta.Author.Length > 80 || ContainsControlChar(doc.Meta.Author))
        {
            issues.Add(new ThemeValidationIssue("INVALID_META_AUTHOR", "$.meta.author", "Theme author is required, <= 80 chars, and must not contain control characters.", true));
        }

        if (doc.Meta is null || string.IsNullOrWhiteSpace(doc.Meta.Version) || doc.Meta.Version.Length > 32 || ContainsControlChar(doc.Meta.Version))
        {
            issues.Add(new ThemeValidationIssue("INVALID_META_VERSION", "$.meta.version", "Theme version is required, <= 32 chars, and must not contain control characters.", true));
        }

        if (doc.Meta?.Description is not null && (doc.Meta.Description.Length > 512 || ContainsDisallowedDescriptionControlChar(doc.Meta.Description)))
        {
            issues.Add(new ThemeValidationIssue("INVALID_META_DESCRIPTION", "$.meta.description", "Theme description must be <= 512 chars and free of disallowed control characters.", true));
        }

        if (!Enum.IsDefined(doc.Family))
        {
            issues.Add(new ThemeValidationIssue("INVALID_SHADER_FAMILY", "$.family", $"Unsupported shader family '{doc.Family}'.", true));
        }

        if (!Enum.IsDefined(doc.BackdropMode))
        {
            issues.Add(new ThemeValidationIssue("INVALID_BACKDROP_MODE", "$.backdropMode", $"Unsupported backdrop mode '{doc.BackdropMode}'.", true));
        }

        if (doc.Numbers is not null)
        {
            foreach (var (k, v) in doc.Numbers)
            {
                if (!ByKey.TryGetValue(k, out var spec) || spec.Kind is not (ThemeParameterKind.Float or ThemeParameterKind.Int))
                {
                    issues.Add(new ThemeValidationIssue("UNKNOWN_NUMBER_PARAM", $"$.numbers.{k}", $"Unknown or non-numeric parameter '{k}'.", true));
                    continue;
                }

                if (!double.IsFinite(v))
                {
                    issues.Add(new ThemeValidationIssue("NON_FINITE_NUMBER", $"$.numbers.{k}", "Value must be finite.", true));
                    continue;
                }

                if (spec.Kind == ThemeParameterKind.Int && v != Math.Truncate(v))
                {
                    issues.Add(new ThemeValidationIssue("NON_INTEGER_PARAM", $"$.numbers.{k}", $"Integer parameter '{k}' cannot have fractional value {v}.", true));
                    continue;
                }

                if ((spec.Min.HasValue && v < spec.Min.Value) || (spec.Max.HasValue && v > spec.Max.Value))
                {
                    issues.Add(new ThemeValidationIssue("OUT_OF_RANGE", $"$.numbers.{k}", $"Value {v} outside [{spec.Min}, {spec.Max}].", true));
                }
            }
        }

        if (doc.Flags is not null)
        {
            foreach (var (k, _) in doc.Flags)
            {
                if (!ByKey.TryGetValue(k, out var spec) || spec.Kind != ThemeParameterKind.Bool)
                {
                    issues.Add(new ThemeValidationIssue("UNKNOWN_FLAG_PARAM", $"$.flags.{k}", $"Unknown or non-boolean parameter '{k}'.", true));
                }
            }
        }

        if (doc.Strings is not null)
        {
            foreach (var (k, v) in doc.Strings)
            {
                if (!ByKey.TryGetValue(k, out var spec) || spec.Kind is not (ThemeParameterKind.Enum or ThemeParameterKind.ColorHex or ThemeParameterKind.String))
                {
                    issues.Add(new ThemeValidationIssue("UNKNOWN_STRING_PARAM", $"$.strings.{k}", $"Unknown or non-string parameter '{k}'.", true));
                    continue;
                }

                if (v is null)
                {
                    issues.Add(new ThemeValidationIssue("NULL_STRING_VALUE", $"$.strings.{k}", "String parameter value cannot be null.", true));
                    continue;
                }

                if (ContainsControlChar(v))
                {
                    issues.Add(new ThemeValidationIssue("INVALID_STRING_CHARS", $"$.strings.{k}", "String parameter value cannot contain control characters.", true));
                    continue;
                }

                if (spec.Kind == ThemeParameterKind.String && string.IsNullOrWhiteSpace(v))
                {
                    issues.Add(new ThemeValidationIssue("EMPTY_STRING_VALUE", $"$.strings.{k}", "String parameter value cannot be empty or whitespace.", true));
                    continue;
                }

                if (spec.Kind == ThemeParameterKind.ColorHex && !ColorHexRegex().IsMatch(v))
                {
                    issues.Add(new ThemeValidationIssue("INVALID_COLOR", $"$.strings.{k}", $"Invalid hex color '{v}'.", true));
                }
                else if (spec.Kind == ThemeParameterKind.Enum && spec.AllowedValues is not null && !spec.AllowedValues.Contains(v, StringComparer.Ordinal))
                {
                    issues.Add(new ThemeValidationIssue("INVALID_ENUM", $"$.strings.{k}", $"Value '{v}' not in allowed set.", true));
                }
                else if (v.Length > 128)
                {
                    issues.Add(new ThemeValidationIssue("STRING_TOO_LONG", $"$.strings.{k}", "String parameter exceeds 128 chars.", true));
                }
            }
        }

        if (doc.Extensions is not null)
        {
            if (doc.Extensions.Count > MaxExtensionEntries)
            {
                issues.Add(new ThemeValidationIssue("EXTENSIONS_TOO_MANY", "$.extensions", $"Extensions count {doc.Extensions.Count} exceeds limit {MaxExtensionEntries}.", true));
            }

            foreach (var (extKey, extVal) in doc.Extensions)
            {
                if (string.IsNullOrWhiteSpace(extKey) || extKey.Length > MaxExtensionKeyLength || ContainsControlChar(extKey))
                {
                    issues.Add(new ThemeValidationIssue("INVALID_EXTENSION_KEY", "$.extensions", $"Extension key must be non-empty, <= {MaxExtensionKeyLength} chars, and free of control characters.", true));
                }

                if (extVal is null || extVal.Length > MaxExtensionValueLength || ContainsControlChar(extVal))
                {
                    issues.Add(new ThemeValidationIssue("INVALID_EXTENSION_VALUE", $"$.extensions.{extKey}", $"Extension value must be non-null, <= {MaxExtensionValueLength} chars, and free of control characters.", true));
                }
            }
        }

        (int ox, int oy) = ComputeSafeOverscanDip(doc);
        if (ox > MaxOverscanDipBudget || oy > MaxOverscanDipBudget)
        {
            issues.Add(new ThemeValidationIssue(
                "OVERSCAN_BUDGET_EXCEEDED",
                "$.numbers",
                $"Combined blur/refraction/dispersion overscan ({ox}x{oy} DIP) exceeds safety budget {MaxOverscanDipBudget} DIP.",
                true));
        }

        bool valid = !issues.Any(i => i.IsError);
        return new ThemeValidationResult(valid, ox, oy, issues);
    }

    private static bool ContainsControlChar(string value)
    {
        foreach (char c in value)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsDisallowedDescriptionControlChar(string value)
    {
        foreach (char c in value)
        {
            if (char.IsControl(c) && c is not ('\r' or '\n' or '\t'))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsParameterApplicableToFamily(ThemeParameterSpec spec, ShaderFamily family)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.ApplicableFamilies is null || spec.ApplicableFamilies.Count == 0)
        {
            return true;
        }

        for (int i = 0; i < spec.ApplicableFamilies.Count; i++)
        {
            if (spec.ApplicableFamilies[i] == family)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 只读诊断：返回主题 JSON 中显式写入、但不属于当前材质家族消费集合的参数提示（IsError=false）。
    /// </summary>
    public static IReadOnlyList<ThemeValidationIssue> LintFamilyApplicability(ThemeDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var warnings = new List<ThemeValidationIssue>();

        void CheckKeys(IEnumerable<string>? keys, string section)
        {
            if (keys is null) return;
            foreach (string key in keys)
            {
                if (!ByKey.TryGetValue(key, out ThemeParameterSpec? spec))
                {
                    continue;
                }

                if (!IsParameterApplicableToFamily(spec, doc.Family))
                {
                    string families = string.Join(", ", spec.ApplicableFamilies!);
                    warnings.Add(new ThemeValidationIssue(
                        "INAPPLICABLE_FAMILY_PARAM",
                        $"$.{section}.{key}",
                        $"Parameter '{key}' is not consumed by shader family '{doc.Family}' (applicable: {families}).",
                        IsError: false));
                }
            }
        }

        CheckKeys(doc.Numbers?.Keys, "numbers");
        CheckKeys(doc.Flags?.Keys, "flags");
        CheckKeys(doc.Strings?.Keys, "strings");
        return warnings;
    }

    private static void CheckDuplicateKeys(ReadOnlySpan<byte> utf8Json, List<ThemeValidationIssue> issues)
    {
        var reader = new Utf8JsonReader(utf8Json, new JsonReaderOptions { MaxDepth = 10, CommentHandling = JsonCommentHandling.Disallow });
        var keyStack = new Stack<HashSet<string>>();
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    keyStack.Push(new HashSet<string>(StringComparer.Ordinal));
                    break;
                case JsonTokenType.EndObject:
                    if (keyStack.Count > 0) keyStack.Pop();
                    break;
                case JsonTokenType.PropertyName:
                    string prop = reader.GetString() ?? string.Empty;
                    if (keyStack.Count > 0 && !keyStack.Peek().Add(prop))
                    {
                        issues.Add(new ThemeValidationIssue("DUPLICATE_JSON_KEY", prop, $"Duplicate JSON property '{prop}'.", true));
                    }
                    break;
            }
        }
    }

    [GeneratedRegex(@"^1\.\d+\.\d+$")]
    private static partial Regex SupportedSchemaVersionRegex();

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9._-]{1,63}$")]
    private static partial Regex SafeIdRegex();

    [GeneratedRegex(@"^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
    private static partial Regex ColorHexRegex();

    private static IReadOnlyList<ThemeParameterSpec> BuildCatalog()
    {
        static ThemeParameterSpec F(string k, string g, double min, double max, double step, double def, params ShaderFamily[]? families) =>
            new(k, g, ThemeParameterKind.Float, min, max, step, def, null, null, null, families is { Length: > 0 } ? families : null);
        static ThemeParameterSpec I(string k, string g, int min, int max, int step, int def) =>
            new(k, g, ThemeParameterKind.Int, min, max, step, def, null, null, null, null);
        static ThemeParameterSpec B(string k, string g, bool def) =>
            new(k, g, ThemeParameterKind.Bool, null, null, null, null, def, null, null, null);
        static ThemeParameterSpec E(string k, string g, string def, params string[] vals) =>
            new(k, g, ThemeParameterKind.Enum, null, null, null, null, null, def, vals, null);
        static ThemeParameterSpec C(string k, string g, string def) =>
            new(k, g, ThemeParameterKind.ColorHex, null, null, null, null, null, def, null, null);
        static ThemeParameterSpec S(string k, string g, string def) =>
            new(k, g, ThemeParameterKind.String, null, null, null, null, null, def, null, null);
        static ThemeParameterSpec ForFamilies(ThemeParameterSpec spec, params ShaderFamily[] families) =>
            spec with { ApplicableFamilies = families };

        // 97 项显式公开参数（按表面/光学/泛光与材质/布局/进度条/趋势/交互/15 色板/4 级字号分域）
        return
        [
            // 1. Surface & Frame (14)
            F("surface.opacity", "surface", 0.04, 1.0, 0.01, 0.92),
            F("surface.cornerRadius", "surface", 0, 32, 1, 16),
            F("surface.cardRadius", "surface", 0, 24, 1, 10),
            F("surface.primaryCut", "surface", -1, 64, 1, -1, ShaderFamily.CyberHud, ShaderFamily.VaporSynth, ShaderFamily.NixieBrass),
            F("surface.secondaryCut", "surface", -1, 64, 1, -1, ShaderFamily.CyberHud),
            F("surface.blurRadius", "surface", 0, 48, 0.5, 14, ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal, ShaderFamily.FluentMica),
            F("surface.borderWidth", "surface", 0, 4, 0.25, 1.0),
            F("surface.borderOpacity", "surface", 0, 1, 0.02, 0.35),
            F("surface.shadowRadius", "surface", 0, 40, 1, 16),
            F("surface.shadowOpacity", "surface", 0, 1, 0.02, 0.45),
            F("surface.grainOpacity", "surface", 0, 0.3, 0.01, 0.03),
            F("surface.grainJitterPx", "surface", 0, 4, 0.25, 0.5),
            I("surface.marginDip", "surface", 0, 48, 1, 0),
            E("surface.visualPreset", "surface", "default", "default", "nebulaAurora", "nixieBrass", "crtPhosphor", "floatingToolbar", "vaporGrid"),

            // 2. Optical & Glass (18)
            F("glass.refractionStrength", "glass", 0, 28, 0.5, 10, ShaderFamily.LiquidGlass),
            F("glass.dispersionStrength", "glass", 0, 8, 0.25, 2.0, ShaderFamily.LiquidGlass),
            F("glass.bevelWidth", "glass", 0, 24, 0.5, 8.0, ShaderFamily.LiquidGlass),
            F("glass.specularIntensity", "glass", 0, 2, 0.05, 0.65),
            F("glass.saturationBoost", "glass", 0.5, 2.0, 0.05, 1.15, ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal, ShaderFamily.FluentMica),
            F("glass.tintOpacity", "glass", 0, 0.9, 0.02, 0.22, ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal, ShaderFamily.FluentMica),
            ForFamilies(B("glass.adaptiveContrast", "glass", true), ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal),
            ForFamilies(B("glass.pointerSpecular", "glass", true), ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal, ShaderFamily.CyberHud, ShaderFamily.HoloChrome),
            ForFamilies(E("glass.layout", "glass", "panel", "panel", "floating"), ShaderFamily.LiquidGlass),
            F("glass.textVibrancy", "glass", 0, 1.0, 0.05, 0.25, ShaderFamily.LiquidGlass),
            F("glass.squircleExponent", "glass", 2.0, 6.0, 0.1, 4.6, ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal),
            F("glass.ior", "glass", 1.0, 2.2, 0.02, 1.48, ShaderFamily.LiquidGlass),
            F("glass.clearCenterRatio", "glass", 0.0, 0.95, 0.02, 0.62, ShaderFamily.LiquidGlass),
            F("glass.fogStrength", "glass", 0.0, 1.0, 0.02, 0.18, ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal),
            F("glass.causticStrength", "glass", 0.0, 2.0, 0.05, 0.42, ShaderFamily.LiquidGlass),
            F("glass.counterHighlight", "glass", 0.0, 2.0, 0.05, 0.30, ShaderFamily.LiquidGlass),
            F("glass.adaptiveContrastStrength", "glass", 0.0, 1.0, 0.05, 1.0, ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal),
            F("glass.pointerLightStrength", "glass", 0.0, 1.5, 0.05, 0.75, ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal, ShaderFamily.CyberHud, ShaderFamily.HoloChrome),

            // 3. Bloom, Glow, Material & Motion (19)
            F("effects.bloomIntensity", "effects", 0, 2.0, 0.05, 0.25),
            F("effects.bloomThreshold", "effects", 0.1, 2.0, 0.05, 0.85),
            F("effects.bloomRadiusPx", "effects", 2, 32, 1, 12),
            F("effects.scanlineIntensity", "effects", 0, 1.0, 0.02, 0.0, ShaderFamily.CrtTerminal, ShaderFamily.Glitch, ShaderFamily.VaporSynth),
            F("effects.vignetteStrength", "effects", 0, 1.0, 0.02, 0.12, ShaderFamily.VaporSynth, ShaderFamily.NixieBrass, ShaderFamily.CrtTerminal,
                ShaderFamily.Thermal, ShaderFamily.NeonSign, ShaderFamily.Glitch, ShaderFamily.AutoCluster, ShaderFamily.Blueprint, ShaderFamily.InkWash, ShaderFamily.CyberHud),
            F("effects.ambientPulseSpeed", "effects", 0, 3.0, 0.05, 0.4),
            F("effects.ambientPulseDepth", "effects", 0, 1.0, 0.02, 0.15),
            I("effects.targetFps", "effects", 10, 120, 5, 30),
            B("effects.reduceMotion", "effects", false),
            F("effects.cathodeMesh", "effects", 0, 1.0, 0.05, 0.65, ShaderFamily.NixieBrass),
            F("effects.phosphorMask", "effects", 0, 1.0, 0.05, 0.62, ShaderFamily.CrtTerminal),
            F("effects.crtCurvature", "effects", 0, 0.15, 0.005, 0.032, ShaderFamily.CrtTerminal),
            F("effects.metalBrush", "effects", 0, 1.0, 0.05, 0.35, ShaderFamily.CyberHud, ShaderFamily.NixieBrass,
                ShaderFamily.NeonSign, ShaderFamily.HoloChrome, ShaderFamily.AutoCluster),
            F("effects.circuitIntensity", "effects", 0, 1.0, 0.05, 0.45, ShaderFamily.CyberHud, ShaderFamily.Glitch),
            F("effects.gridIntensity", "effects", 0, 1.0, 0.05, 0.55, ShaderFamily.VaporSynth,
                ShaderFamily.Thermal, ShaderFamily.SegmentLcd, ShaderFamily.EInk, ShaderFamily.AutoCluster, ShaderFamily.Blueprint, ShaderFamily.InkWash),
            F("effects.tubeSpecular", "effects", 0, 1.0, 0.05, 0.45, ShaderFamily.NixieBrass, ShaderFamily.NeonSign, ShaderFamily.HoloChrome),
            F("effects.materialGlow", "effects", 0, 2.0, 0.05, 0.65, ShaderFamily.CyberHud, ShaderFamily.VaporSynth, ShaderFamily.NixieBrass, ShaderFamily.CrtTerminal,
                ShaderFamily.Thermal, ShaderFamily.NeonSign, ShaderFamily.SegmentLcd, ShaderFamily.Glitch, ShaderFamily.HoloChrome, ShaderFamily.AutoCluster),
            F("effects.flickerStrength", "effects", 0, 0.5, 0.02, 0.06, ShaderFamily.NixieBrass, ShaderFamily.CrtTerminal, ShaderFamily.NeonSign, ShaderFamily.Glitch),
            ForFamilies(I("effects.scannerPeriodMs", "effects", 800, 8000, 100, 3200), ShaderFamily.CyberHud),

            // 4. Layout & Geometry (8)
            I("layout.panelWidthDip", "layout", 120, 1200, 4, 260),
            I("layout.outerPaddingDip", "layout", 4, 32, 1, 12),
            I("layout.cardGapDip", "layout", 2, 24, 1, 8),
            I("layout.rowHeightDip", "layout", 18, 48, 1, 26),
            I("layout.bentoThresholdDip", "layout", 300, 640, 10, 340),
            E("layout.headerPlacement", "layout", "inside", "inside", "outside", "hidden"),
            E("layout.labelVisibility", "layout", "auto", "auto", "full", "short", "hidden"),
            E("layout.gaugeMode", "layout", "bar", "bar", "ring300", "compact", "sparkline"),

            // 5. Bars, Rings & Sparklines (11)
            E("bar.shape", "bar", "pill", "pill", "rounded", "sharp", "segmented", "chamfer"),
            E("bar.style", "bar", "gradient", "gradient", "solid", "texture"),
            I("bar.segments", "bar", 0, 48, 1, 12),
            F("bar.segmentGapDip", "bar", 0.5, 6, 0.5, 2.0),
            F("bar.heightScale", "bar", 0.4, 2.0, 0.05, 1.0),
            F("bar.highlightOpacity", "bar", 0, 1.0, 0.05, 0.35),
            F("bar.glowIntensity", "bar", 0, 1.5, 0.05, 0.4),
            B("sparkline.enabled", "sparkline", true),
            E("sparkline.style", "sparkline", "area", "area", "line", "bars"),
            I("sparkline.heightDip", "sparkline", 8, 28, 1, 16),
            F("sparkline.glowIntensity", "sparkline", 0, 1.5, 0.05, 0.35),

            // 6. Interactive & Trends (4)
            B("interactive.hoverBadge", "interactive", true),
            B("interactive.inlineTrend90s", "interactive", true),
            F("interactive.hoverElevation", "interactive", 0, 1.0, 0.05, 0.3),
            I("interactive.trendStrokeWidth", "interactive", 1, 4, 1, 2),

            // 7. Palette Colors (15)
            C("color.panelBg", "color", "#141824E6"),
            C("color.cardBg", "color", "#1E2538C8"),
            C("color.border", "color", "#7CE8FF66"),
            C("color.textPrimary", "color", "#F4F8FFFF"),
            C("color.textSecondary", "color", "#A8B8D0FF"),
            C("color.textMuted", "color", "#6F7F99FF"),
            C("color.accentPrimary", "color", "#38E8FFFF"),
            C("color.accentSecondary", "color", "#FF4FD8FF"),
            C("color.statusWarn", "color", "#FFB84DFF"),
            C("color.statusCrit", "color", "#FF4D6DFF"),
            C("color.barBackground", "color", "#FFFFFF1A"),
            C("color.barLow", "color", "#38E8FFFF"),
            C("color.barMid", "color", "#FFB84DFF"),
            C("color.barHigh", "color", "#FF4D6DFF"),
            C("color.valueSafe", "color", "#4EE59BFF"),

            // 8. Typography (8)
            S("font.family", "font", "Segoe UI Variable"),
            S("font.monoFamily", "font", "Cascadia Mono"),
            F("font.scale", "font", 0.75, 1.5, 0.05, 1.0),
            E("font.valueWeight", "font", "semibold", "normal", "medium", "semibold", "bold"),
            F("font.titleSizeDip", "font", 0, 28, 0.5, 0),
            F("font.groupSizeDip", "font", 0, 24, 0.5, 0),
            F("font.labelSizeDip", "font", 0, 24, 0.5, 0),
            F("font.valueSizeDip", "font", 0, 32, 0.5, 0)
        ];
    }
}
