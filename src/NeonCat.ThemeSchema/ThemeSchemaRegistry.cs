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
    public const int MaxOverscanPxBudget = 128;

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

    /// <summary>
    /// 按多 Pass 最大采样路径累计计算安全超采样边距：
    /// O = ceil(max_p sum_{i in p} r_i * s_i)。
    /// </summary>
    public static (int OverscanX, int OverscanY) ComputeSafeOverscanPx(ThemeDocument doc)
    {
        if (doc.BackdropMode is BackdropMode.None or BackdropMode.Procedural)
        {
            return (0, 0);
        }

        double blurRadius = GetNum(doc, "surface.blurRadius", 14.0);
        double refraction = GetNum(doc, "glass.refractionStrength", 10.0);
        double dispersion = GetNum(doc, "glass.dispersionStrength", 2.5);
        double noiseJitter = GetNum(doc, "surface.grainJitterPx", 1.0);
        const double bilinearPad = 2.0;

        // Dual Kawase 3 级降采样(1/2, 1/4, 1/8) + 上采样，支持域按 1.5x 有效核半径保守累计
        double blurSupport = blurRadius > 0.5 ? blurRadius * 1.5 : 0.0;
        double opticalSupport = doc.Family == ShaderFamily.LiquidGlass
            ? refraction + dispersion * 1.5
            : 0.0;

        int pad = (int)Math.Ceiling(blurSupport + opticalSupport + noiseJitter + bilinearPad);
        int clamped = Math.Clamp(pad, 4, MaxOverscanPxBudget * 2);
        return (clamped, clamped);
    }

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

        if (doc.Meta is null || string.IsNullOrWhiteSpace(doc.Meta.Id) || !SafeIdRegex().IsMatch(doc.Meta.Id))
        {
            issues.Add(new ThemeValidationIssue("INVALID_META_ID", "$.meta.id", "Theme id must match ^[a-zA-Z0-9][a-zA-Z0-9._-]{1,63}$.", true));
        }

        if (doc.Meta is null || string.IsNullOrWhiteSpace(doc.Meta.Name) || doc.Meta.Name.Length > 80)
        {
            issues.Add(new ThemeValidationIssue("INVALID_META_NAME", "$.meta.name", "Theme name is required and <= 80 chars.", true));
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

        (int ox, int oy) = ComputeSafeOverscanPx(doc);
        if (ox > MaxOverscanPxBudget || oy > MaxOverscanPxBudget)
        {
            issues.Add(new ThemeValidationIssue(
                "OVERSCAN_BUDGET_EXCEEDED",
                "$.numbers",
                $"Combined blur/refraction/dispersion overscan ({ox}x{oy}px) exceeds safety budget {MaxOverscanPxBudget}px.",
                true));
        }

        bool valid = !issues.Any(i => i.IsError);
        return new ThemeValidationResult(valid, ox, oy, issues);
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

    private static double GetNum(ThemeDocument doc, string key, double fallback) =>
        doc.Numbers is not null && doc.Numbers.TryGetValue(key, out double v) && double.IsFinite(v) ? v : fallback;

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

        // 97 项显式公开参数（按表面/光学/泛光与材质/布局/进度条/趋势/交互/15 色板/4 级字号分域）
        return
        [
            // 1. Surface & Frame (14)
            F("surface.opacity", "surface", 0.04, 1.0, 0.01, 0.92),
            F("surface.cornerRadius", "surface", 0, 32, 1, 16),
            F("surface.cardRadius", "surface", 0, 24, 1, 10),
            F("surface.primaryCut", "surface", -1, 64, 1, -1, ShaderFamily.CyberHud, ShaderFamily.VaporSynth, ShaderFamily.NixieBrass),
            F("surface.secondaryCut", "surface", -1, 64, 1, -1, ShaderFamily.CyberHud, ShaderFamily.VaporSynth, ShaderFamily.NixieBrass),
            F("surface.blurRadius", "surface", 0, 48, 0.5, 14),
            F("surface.borderWidth", "surface", 0, 4, 0.25, 1.0),
            F("surface.borderOpacity", "surface", 0, 1, 0.02, 0.35),
            F("surface.shadowRadius", "surface", 0, 40, 1, 16),
            F("surface.shadowOpacity", "surface", 0, 1, 0.02, 0.45),
            F("surface.grainOpacity", "surface", 0, 0.3, 0.01, 0.03),
            F("surface.grainJitterPx", "surface", 0, 4, 0.25, 0.5),
            I("surface.marginDip", "surface", 0, 48, 1, 0),
            E("surface.visualPreset", "surface", "default", "default", "nebulaAurora", "nixieBrass", "crtPhosphor", "floatingToolbar", "vaporGrid"),

            // 2. Optical & Glass (18)
            F("glass.refractionStrength", "glass", 0, 28, 0.5, 10),
            F("glass.dispersionStrength", "glass", 0, 8, 0.25, 2.0),
            F("glass.bevelWidth", "glass", 0, 24, 0.5, 8.0),
            F("glass.specularIntensity", "glass", 0, 2, 0.05, 0.65),
            F("glass.saturationBoost", "glass", 0.5, 2.0, 0.05, 1.15),
            F("glass.tintOpacity", "glass", 0, 0.9, 0.02, 0.22),
            B("glass.adaptiveContrast", "glass", true),
            B("glass.pointerSpecular", "glass", true),
            E("glass.layout", "glass", "panel", "panel", "floating"),
            F("glass.textVibrancy", "glass", 0, 1.0, 0.05, 0.25),
            F("glass.squircleExponent", "glass", 2.0, 6.0, 0.1, 4.6),
            F("glass.ior", "glass", 1.0, 2.2, 0.02, 1.48),
            F("glass.clearCenterRatio", "glass", 0.0, 0.95, 0.02, 0.62),
            F("glass.fogStrength", "glass", 0.0, 1.0, 0.02, 0.18),
            F("glass.causticStrength", "glass", 0.0, 2.0, 0.05, 0.42),
            F("glass.counterHighlight", "glass", 0.0, 2.0, 0.05, 0.30),
            F("glass.adaptiveContrastStrength", "glass", 0.0, 1.0, 0.05, 1.0),
            F("glass.pointerLightStrength", "glass", 0.0, 1.5, 0.05, 0.75),

            // 3. Bloom, Glow, Material & Motion (19)
            F("effects.bloomIntensity", "effects", 0, 2.0, 0.05, 0.25),
            F("effects.bloomThreshold", "effects", 0.1, 2.0, 0.05, 0.85),
            F("effects.bloomRadiusPx", "effects", 2, 32, 1, 12),
            F("effects.scanlineIntensity", "effects", 0, 1.0, 0.02, 0.0),
            F("effects.vignetteStrength", "effects", 0, 1.0, 0.02, 0.12),
            F("effects.ambientPulseSpeed", "effects", 0, 3.0, 0.05, 0.4),
            F("effects.ambientPulseDepth", "effects", 0, 1.0, 0.02, 0.15),
            I("effects.targetFps", "effects", 10, 120, 5, 30),
            B("effects.reduceMotion", "effects", false),
            F("effects.cathodeMesh", "effects", 0, 1.0, 0.05, 0.65),
            F("effects.phosphorMask", "effects", 0, 1.0, 0.05, 0.62),
            F("effects.crtCurvature", "effects", 0, 0.15, 0.005, 0.032),
            F("effects.metalBrush", "effects", 0, 1.0, 0.05, 0.35),
            F("effects.circuitIntensity", "effects", 0, 1.0, 0.05, 0.45),
            F("effects.gridIntensity", "effects", 0, 1.0, 0.05, 0.55),
            F("effects.tubeSpecular", "effects", 0, 1.0, 0.05, 0.45),
            F("effects.materialGlow", "effects", 0, 2.0, 0.05, 0.65),
            F("effects.flickerStrength", "effects", 0, 0.5, 0.02, 0.06),
            I("effects.scannerPeriodMs", "effects", 800, 8000, 100, 3200),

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
