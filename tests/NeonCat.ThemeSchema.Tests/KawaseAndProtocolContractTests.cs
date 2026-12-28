using System.Text.Json;
using NeonCat.Contracts;
using NeonCat.Protocol;
using Xunit;

namespace NeonCat.ThemeSchema.Tests;

public sealed class KawaseAndProtocolContractTests
{
    [Fact]
    public void SchemaBlurSupportBound_DominatesActualRecursiveSupport_AcrossAllMod8ResiduesFrom64To4096()
    {
        double[] blurScales = [0.5, 0.75, 1.0, 1.2857, 1.75, 2.5];
        bool[] pass5Modes = [false, true];

        foreach (double blurScale in blurScales)
        {
            foreach (bool includePass5 in pass5Modes)
            {
                double schemaBound = KawaseSupportCalculator.ComputeDimensionIndependentSchemaBlurSupportDip(blurScale, includePass5);
                for (int n0 = 64; n0 <= 4096; n0++)
                {
                    double actual = KawaseSupportCalculator.ComputeAxisBlurSupportPx(n0, 1.0f, blurScale, pyramidDepth: 3, includePass5);
                    Assert.True(
                        schemaBound + 1e-9 >= actual,
                        $"SchemaBound {schemaBound:F4} < actual {actual:F4} at N0={n0}, blurScale={blurScale}, pass5={includePass5}");
                }
            }
        }
    }

    [Fact]
    public void SolveRuntimeBudget_DegradesGracefullyAcrossDepthsAndZeroOpticalBudget()
    {
        // Tight margin forces depth-0 fallback and zero optical displacement
        KawaseRuntimeBudgetResult zeroRes = KawaseSupportCalculator.SolveRuntimeBudget(
            prepW: 317,
            prepH: 139,
            dpiScale: 1.0f,
            requestedBlurScale: 1.5,
            includePass5: true,
            requestedOpticalPx: 20.0,
            availableMarginPx: 1.0);
        Assert.Equal(0, zeroRes.PyramidDepth);
        Assert.Equal(0f, zeroRes.EffectiveOpticalBudgetPx);
        Assert.True(zeroRes.SkipPass5);

        // Moderate margin steps down pyramid depth and satisfies actual support bound
        KawaseRuntimeBudgetResult midRes = KawaseSupportCalculator.SolveRuntimeBudget(
            prepW: 401,
            prepH: 127,
            dpiScale: 2.0f,
            requestedBlurScale: 2.0,
            includePass5: true,
            requestedOpticalPx: 18.0,
            availableMarginPx: 32.0);
        Assert.InRange(midRes.PyramidDepth, 0, 3);
        double actualX = midRes.EffectiveOpticalBudgetPx + KawaseSupportCalculator.ComputeAxisBlurSupportPx(
            401, 2.0f, midRes.EffectiveBlurScale, midRes.PyramidDepth, !midRes.SkipPass5);
        double actualY = midRes.EffectiveOpticalBudgetPx + KawaseSupportCalculator.ComputeAxisBlurSupportPx(
            127, 2.0f, midRes.EffectiveBlurScale, midRes.PyramidDepth, !midRes.SkipPass5);
        Assert.True(Math.Max(actualX, actualY) <= 32.0 + 1e-3);
    }

    [Fact]
    public void ApplicableFamilies_IncludeUnionExtendedFamiliesForScanlineAndVignette()
    {
        ThemeParameterSpec scanline = Assert.Single(ThemeSchemaRegistry.Parameters, p => p.Key == "effects.scanlineIntensity");
        Assert.True(ThemeSchemaRegistry.IsParameterApplicableToFamily(scanline, ShaderFamily.CrtTerminal));
        Assert.True(ThemeSchemaRegistry.IsParameterApplicableToFamily(scanline, ShaderFamily.Glitch));
        Assert.True(ThemeSchemaRegistry.IsParameterApplicableToFamily(scanline, ShaderFamily.VaporSynth));

        ThemeParameterSpec vignette = Assert.Single(ThemeSchemaRegistry.Parameters, p => p.Key == "effects.vignetteStrength");
        Assert.True(ThemeSchemaRegistry.IsParameterApplicableToFamily(vignette, ShaderFamily.CyberHud));
        Assert.True(ThemeSchemaRegistry.IsParameterApplicableToFamily(vignette, ShaderFamily.VaporSynth));
        Assert.True(ThemeSchemaRegistry.IsParameterApplicableToFamily(vignette, ShaderFamily.InkWash));
    }

    [Fact]
    public void ProtocolValidator_EnforcesSubscribeIntervalAndNetworkExclusionRules()
    {
        Assert.True(SensorProtocolValidator.TryValidateSubscribeInterval(null, out _));
        Assert.True(SensorProtocolValidator.TryValidateSubscribeInterval(250, out _));
        Assert.True(SensorProtocolValidator.TryValidateSubscribeInterval(10_000, out _));
        Assert.False(SensorProtocolValidator.TryValidateSubscribeInterval(249, out string? errLow));
        Assert.Equal("INVALID_SUBSCRIBE_INTERVAL", errLow);
        Assert.False(SensorProtocolValidator.TryValidateSubscribeInterval(10_001, out string? errHigh));
        Assert.Equal("INVALID_SUBSCRIBE_INTERVAL", errHigh);

        Assert.True(SensorProtocolValidator.TryValidateNetworkExclusionConfig(
            new NetworkExclusionConfigDto(true, Rules: ["10.0.0.0/8"], TargetInterfaceIndex: null), out _));
        Assert.True(SensorProtocolValidator.TryValidateNetworkExclusionConfig(
            new NetworkExclusionConfigDto(true, Rules: null, TargetInterfaceIndex: 5, ReuseRuleToken: "tok-1"), out _));
        Assert.False(SensorProtocolValidator.TryValidateNetworkExclusionConfig(
            new NetworkExclusionConfigDto(true, Rules: ["10.0.0.0/8"], TargetInterfaceIndex: 5, ReuseRuleToken: "tok-1"), out _));
        Assert.False(SensorProtocolValidator.TryValidateNetworkExclusionConfig(
            new NetworkExclusionConfigDto(true, Rules: null, TargetInterfaceIndex: 5, ReuseRuleToken: null), out _));
        Assert.False(SensorProtocolValidator.TryValidateNetworkExclusionConfig(
            new NetworkExclusionConfigDto(true, Rules: ["10.0.0.0/8"], TargetInterfaceIndex: -1), out string? errIf));
        Assert.Equal("INVALID_TARGET_INTERFACE_INDEX", errIf);
        Assert.False(SensorProtocolValidator.TryValidateNetworkExclusionConfig(
            new NetworkExclusionConfigDto(false, Rules: null, TargetInterfaceIndex: null, ReuseRuleToken: "tok-1"), out _));
    }

    [Fact]
    public void ProtocolAndContractDtos_RoundTripOptionalV06Fields_ViaSourceGeneratedContexts()
    {
        SensorPipeResponse resp = new(
            ProtocolMajor: 1,
            ProtocolMinor: 1,
            RequestId: "cap-1",
            Ok: true,
            ErrorCode: null,
            NetworkExclusionStatus: new NetworkExclusionStatusDto("Running", null, 10, 20, 3, 0, 1, ActiveRuleToken: "tok-abc"),
            SupportsNetworkExclusionToken: true);
        byte[] respJson = JsonSerializer.SerializeToUtf8Bytes(resp, SensorProtocolJsonContext.Default.SensorPipeResponse);
        SensorPipeResponse? parsedResp = JsonSerializer.Deserialize(respJson, SensorProtocolJsonContext.Default.SensorPipeResponse);
        Assert.NotNull(parsedResp);
        Assert.True(parsedResp!.SupportsNetworkExclusionToken);
        Assert.Equal("tok-abc", parsedResp.NetworkExclusionStatus?.ActiveRuleToken);

        WebMonitorPublicSnapshot snap = new(
            SequenceId: 1,
            MonotonicTimestampMs: 100,
            ThemeFamily: "CyberHud",
            AccentHex: "#00E5FF",
            BgHex: "#0B1020",
            TextHex: "#FFFFFF",
            Samples: [],
            ActiveScenarioNames: ["Default"],
            CurrentScenarioName: "Default",
            AvailableThemeIds: ["cyber_hud_mecha_cyan"],
            CurrentThemeId: "cyber_hud_mecha_cyan",
            AccentSecondaryHex: "#FF4FD8");
        byte[] snapJson = JsonSerializer.SerializeToUtf8Bytes(snap, NeonCatSceneAndControlJsonContext.Default.WebMonitorPublicSnapshot);
        WebMonitorPublicSnapshot? parsedSnap = JsonSerializer.Deserialize(snapJson, NeonCatSceneAndControlJsonContext.Default.WebMonitorPublicSnapshot);
        Assert.NotNull(parsedSnap);
        Assert.Equal("#FF4FD8", parsedSnap!.AccentSecondaryHex);
    }

    [Fact]
    public void ThemeSchemaValidator_RejectsNullString_OutOfRangeEnums_FractionalInt_InvalidSchemaVersion_AndOversizedExtensions()
    {
        ThemeDocument baseDoc = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "strict_check", "Strict Check");

        ThemeDocument withNullStr = baseDoc with
        {
            Strings = new Dictionary<string, string>(baseDoc.Strings, StringComparer.Ordinal)
        };
        withNullStr.Strings["font.family"] = null!;
        ThemeValidationResult rNull = ThemeSchemaRegistry.ValidateDocument(withNullStr);
        Assert.False(rNull.IsValid);
        Assert.Contains(rNull.Issues, i => i.Code == "NULL_STRING_VALUE");

        ThemeDocument badEnum = baseDoc with { Family = (ShaderFamily)999, BackdropMode = (BackdropMode)777 };
        ThemeValidationResult rEnum = ThemeSchemaRegistry.ValidateDocument(badEnum);
        Assert.False(rEnum.IsValid);
        Assert.Contains(rEnum.Issues, i => i.Code == "INVALID_SHADER_FAMILY");
        Assert.Contains(rEnum.Issues, i => i.Code == "INVALID_BACKDROP_MODE");

        ThemeDocument fractionalInt = baseDoc with
        {
            Numbers = new Dictionary<string, double>(baseDoc.Numbers, StringComparer.Ordinal)
        };
        fractionalInt.Numbers["effects.targetFps"] = 30.5;
        ThemeValidationResult rInt = ThemeSchemaRegistry.ValidateDocument(fractionalInt);
        Assert.False(rInt.IsValid);
        Assert.Contains(rInt.Issues, i => i.Code == "NON_INTEGER_PARAM");

        ThemeDocument badSchema = baseDoc with { Meta = baseDoc.Meta with { SchemaVersion = "2.0.0" } };
        ThemeValidationResult rSchema = ThemeSchemaRegistry.ValidateDocument(badSchema);
        Assert.False(rSchema.IsValid);
        Assert.Contains(rSchema.Issues, i => i.Code == "INVALID_SCHEMA_VERSION");

        var exts = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i <= ThemeSchemaRegistry.MaxExtensionEntries; i++)
        {
            exts[$"k{i}"] = "v";
        }
        exts["bad"] = new string('x', ThemeSchemaRegistry.MaxExtensionValueLength + 1);
        ThemeDocument badExt = baseDoc with { Extensions = exts };
        ThemeValidationResult rExt = ThemeSchemaRegistry.ValidateDocument(badExt);
        Assert.False(rExt.IsValid);
        Assert.Contains(rExt.Issues, i => i.Code == "EXTENSIONS_TOO_MANY");
        Assert.Contains(rExt.Issues, i => i.Code == "INVALID_EXTENSION_VALUE");
    }

    [Fact]
    public void ProtocolValidator_ValidatesSubscribeMetrics_NetworkRuleLimit_AndLifecycleShutdownPayload()
    {
        var emptySub = new SensorPipeRequest(1, 1, "req-sub-empty", SensorPipeOperation.Subscribe, MetricIds: []);
        Assert.False(SensorProtocolValidator.TryValidateRequest(emptySub, out string? subErr));
        Assert.Equal("EMPTY_METRIC_LIST", subErr);

        string[] tooManyRules = Enumerable.Range(0, 513).Select(i => $"10.0.{i / 256}.{i % 256}/32").ToArray();
        var netTooMany = new NetworkExclusionConfigDto(true, Rules: tooManyRules);
        Assert.False(SensorProtocolValidator.TryValidateNetworkExclusionConfig(netTooMany, out string? netErr));
        Assert.Equal("NETWORK_EXCLUSION_RULE_QUOTA_EXCEEDED", netErr);

        // Capability authorization runs before ConfigureNetworkExclusion payload rejection in server dispatch
        var netReq = new SensorPipeRequest(1, 1, "req-net-1", SensorPipeOperation.ConfigureNetworkExclusion, NetworkExclusionConfig: netTooMany);
        Assert.True(SensorProtocolValidator.TryValidateRequest(netReq, out _));

        // Independent RequestId on ShutdownPayload is valid, while out-of-range timeout or empty RequestId fails
        var validShutdown = new LifecyclePipeRequest(1, "outer-1", LifecycleOperation.Shutdown,
            new LifecycleShutdownRequest("user_exit", 5000, "inner-payload-1"));
        Assert.True(SensorProtocolValidator.TryValidateLifecycleRequest(validShutdown, out _));

        var badTimeout = new LifecyclePipeRequest(1, "outer-2", LifecycleOperation.Shutdown,
            new LifecycleShutdownRequest("user_exit", 0, "inner-payload-2"));
        Assert.False(SensorProtocolValidator.TryValidateLifecycleRequest(badTimeout, out string? shutTimeErr));
        Assert.Equal("INVALID_SHUTDOWN_TIMEOUT", shutTimeErr);

        var badPayloadReqId = new LifecyclePipeRequest(1, "outer-3", LifecycleOperation.Shutdown,
            new LifecycleShutdownRequest("user_exit", 5000, "   "));
        Assert.False(SensorProtocolValidator.TryValidateLifecycleRequest(badPayloadReqId, out string? shutIdErr));
        Assert.Equal("INVALID_SHUTDOWN_REQUEST_ID", shutIdErr);
    }

    [Fact]
    public void KawaseSupportCalculator_DispersionDefaultMatchesRegistry()
    {
        ThemeDocument defaults = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "def_disp", "Default Dispersion");
        double expected = KawaseSupportCalculator.ComputeCombinedOpticalDisplacementDip(defaults);

        ThemeDocument withoutDispKey = defaults with
        {
            Numbers = defaults.Numbers.Where(kv => kv.Key != "glass.dispersionStrength").ToDictionary(kv => kv.Key, kv => kv.Value)
        };
        double fallback = KawaseSupportCalculator.ComputeCombinedOpticalDisplacementDip(withoutDispKey);
        Assert.Equal(expected, fallback, precision: 6);
    }

    [Fact]
    public void KawaseSupportCalculator_SanitizesNaNAndInfinityInputs()
    {
        Assert.Equal(0, KawaseSupportCalculator.ComputePreDownLevels(float.NaN));
        Assert.Equal(1.0f, KawaseSupportCalculator.ComputeResidualScale(float.NaN));
        Assert.True(double.IsFinite(KawaseSupportCalculator.ComputeCombinedOpticalDisplacementDip(
            ShaderFamily.LiquidGlass, double.NaN, double.PositiveInfinity, double.NaN, double.PositiveInfinity, false)));
        Assert.True(double.IsFinite(KawaseSupportCalculator.ComputeCombinedOpticalDisplacementPx(
            ShaderFamily.LiquidGlass, double.NaN, 2.0, double.NaN, 0.03, false, float.NaN)));
        double axisSupport = KawaseSupportCalculator.ComputeAxisBlurSupportPx(200, float.NaN, double.NaN, 3, true);
        Assert.Equal(KawaseSupportCalculator.ComputeAxisBlurSupportPx(200, 1.0f, 0.0, 3, true), axisSupport, precision: 6);
        Assert.Equal(1.0, KawaseSupportCalculator.ComputeDimensionIndependentSchemaBlurSupportDip(double.NaN, true));
        Assert.Equal(1.0, KawaseSupportCalculator.ComputeDimensionIndependentSchemaBlurSupportDip(double.PositiveInfinity, true));

        ThemeDocument defaults = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "nan_dpi", "NaN DPI");
        (int ox, int oy) = KawaseSupportCalculator.ComputeSafeOverscanForSurfacePx(defaults, float.NaN, 260, 420);
        Assert.InRange(ox, 4, ThemeSchemaRegistry.MaxOverscanPxBudget);
        Assert.Equal(ox, oy);

        KawaseRuntimeBudgetResult infBudget = KawaseSupportCalculator.SolveRuntimeBudget(
            400, 400, float.NaN, double.PositiveInfinity, true, double.NaN, double.NaN);
        Assert.Equal(0, infBudget.PyramidDepth);
        Assert.Equal(0f, infBudget.EffectiveBlurScale);
        Assert.Equal(0f, infBudget.EffectiveOpticalBudgetPx);
        Assert.True(infBudget.SkipPass5);
    }

    [Fact]
    public void SceneContracts_CustomColorHex_DefaultsNullAndRoundTripsCleanly()
    {
        var defaultRow = new SemanticMetricRow(
            MetricId: "cpu.total",
            DeviceId: "cpu0",
            DisplayLabel: "CPU Load",
            ShortLabel: "CPU",
            FallbackLabel: "CPU",
            LabelVisibility: LabelVisibilityMode.Auto,
            FormattedValue: "42",
            Unit: "%",
            NormalizedRatio: 0.42,
            Severity: AlertSeverity.Normal,
            Quality: SampleQuality.Good,
            SparklineSamples: null,
            Trend90sSamples: null,
            IsExpandedTrend: false);
        Assert.Null(defaultRow.CustomColorHex);

        var coloredRow = defaultRow with { CustomColorHex = "#38BDF8" };
        var coloredSlot = new TaskbarMetricSlot(
            MetricId: "gpu.core",
            DisplayLabel: "GPU",
            ShortLabel: "GPU",
            FallbackLabel: "GPU",
            LabelVisibility: LabelVisibilityMode.Auto,
            FormattedValue: "55",
            NormalizedRatio: 0.55,
            Severity: AlertSeverity.Normal,
            MiniSparkline: null,
            CustomColorHex: "#F59E0B");

        var defaultSlot = new TaskbarMetricSlot(
            MetricId: "mem.used",
            DisplayLabel: "RAM",
            ShortLabel: "RAM",
            FallbackLabel: "RAM",
            LabelVisibility: LabelVisibilityMode.Auto,
            FormattedValue: "60",
            NormalizedRatio: 0.60,
            Severity: AlertSeverity.Normal,
            MiniSparkline: null);
        Assert.Null(defaultSlot.CustomColorHex);

        var scene = new SemanticSceneDocument(
            SceneVersion: 1,
            MonotonicTimestampMs: 100,
            ThemeId: "liquid_glass_aurora",
            Orientation: PanelOrientation.Vertical,
            GaugeMode: GaugeVisualMode.Bar,
            EnableBentoWhenWide: true,
            TargetPanelWidthDip: 320,
            HoveredCardId: null,
            Groups: [new SemanticMetricGroup("cpu", "CPU", true, [defaultRow, coloredRow])],
            ActiveAlertBanners: []);

        var taskbarScene = new TaskbarSceneDocument(
            SceneVersion: 1,
            MonotonicTimestampMs: 100,
            Style: TaskbarVisualStyle.Clean,
            DarkSystemTheme: true,
            Slots: [defaultSlot, coloredSlot]);

        string sceneJson = JsonSerializer.Serialize(scene, NeonCatSceneAndControlJsonContext.Default.SemanticSceneDocument);
        SemanticSceneDocument? roundTrippedScene = JsonSerializer.Deserialize(
            sceneJson,
            NeonCatSceneAndControlJsonContext.Default.SemanticSceneDocument);
        Assert.NotNull(roundTrippedScene);
        Assert.Null(roundTrippedScene!.Groups[0].Rows[0].CustomColorHex);
        Assert.Equal("#38BDF8", roundTrippedScene.Groups[0].Rows[1].CustomColorHex);

        string taskbarJson = JsonSerializer.Serialize(taskbarScene, NeonCatSceneAndControlJsonContext.Default.TaskbarSceneDocument);
        TaskbarSceneDocument? roundTrippedTaskbar = JsonSerializer.Deserialize(
            taskbarJson,
            NeonCatSceneAndControlJsonContext.Default.TaskbarSceneDocument);
        Assert.NotNull(roundTrippedTaskbar);
        Assert.Null(roundTrippedTaskbar!.Slots[0].CustomColorHex);
        Assert.Equal("#F59E0B", roundTrippedTaskbar.Slots[1].CustomColorHex);
    }
}
