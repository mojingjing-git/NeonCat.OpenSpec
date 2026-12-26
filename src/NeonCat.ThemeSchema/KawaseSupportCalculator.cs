namespace NeonCat.ThemeSchema;

/// <summary>
/// 运行时模糊金字塔与光学位移预算求解结果。
/// </summary>
public readonly record struct KawaseRuntimeBudgetResult(
    int PyramidDepth,
    float EffectiveBlurScale,
    float EffectiveOpticalBudgetPx,
    bool SkipPass5);

/// <summary>
/// 共享的双重 Kawase 模糊金字塔与光学位移递归支撑界计算器。
/// 供 ThemeSchemaRegistry、DirectWriteLayoutEngine 与 GpuRenderGraph 共同使用。
/// </summary>
public static class KawaseSupportCalculator
{
    public const int MinSchemaReferenceAxisPx = 64;
    public const int MaxPhysicalOverscanPx = ThemeSchemaRegistry.MaxOverscanPxBudget * 2;
    public const double CardBevelKickDip = 2.2;
    public const double MaxGrainJitterDip = 4.0;
    public const double MinSupportedDpiScale = 0.5;
    public const double MaxSupportedDpiScale = 4.0;

    public static int ComputePreDownLevels(float dpiScale)
    {
        float safeDpi = SanitizeDpi(dpiScale);
        if (safeDpi >= 2.75f) return 2;
        if (safeDpi >= 1.5f) return 1;
        return 0;
    }

    public static float ComputeResidualScale(float dpiScale)
    {
        float safeDpi = SanitizeDpi(dpiScale);
        int preDownLevels = ComputePreDownLevels(safeDpi);
        int preDecim = 1 << preDownLevels;
        return safeDpi / preDecim;
    }

    public static double ComputeBlurScale(double blurRadiusDip) =>
        blurRadiusDip > 0.5 ? Math.Clamp(blurRadiusDip / 14.0, 0.5, 2.5) : 0.0;

    public static bool FamilyIncludesPass5(ShaderFamily family) =>
        family is not (ShaderFamily.FrostedMinimal or ShaderFamily.FluentMica);

    public static bool RequiresBackdropOverscan(ThemeDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        BackdropMode effectiveMode = ThemeSchemaRegistry.ResolveBackdropMode(doc);
        if (effectiveMode == BackdropMode.None)
        {
            return false;
        }

        double blurRadius = GetNum(doc, "surface.blurRadius", 14.0);
        if (effectiveMode == BackdropMode.Procedural)
        {
            return doc.Family == ShaderFamily.LiquidGlass ||
                   (doc.Family is ShaderFamily.FrostedMinimal or ShaderFamily.FluentMica && blurRadius > 0.5);
        }

        return true;
    }

    public static double ComputeCombinedOpticalDisplacementDip(ThemeDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        double refraction = GetNum(doc, "glass.refractionStrength", 10.0);
        double dispersion = GetNum(doc, "glass.dispersionStrength", 2.0);
        double grainJitter = GetNum(doc, "surface.grainJitterPx", 0.5);
        double grainOpacity = GetNum(doc, "surface.grainOpacity", 0.03);
        bool isFloating = doc.Strings is not null &&
                          doc.Strings.TryGetValue("glass.layout", out string? layoutMode) &&
                          string.Equals(layoutMode, "floating", StringComparison.OrdinalIgnoreCase);

        return ComputeCombinedOpticalDisplacementDip(
            doc.Family,
            refraction,
            dispersion,
            grainJitter,
            grainOpacity,
            isFloating);
    }

    public static double ComputeCombinedOpticalDisplacementDip(
        ShaderFamily family,
        double refractionDip,
        double dispersionDip,
        double grainJitterDip,
        double grainOpacity,
        bool isFloatingLayout)
    {
        double clampedJitter = SanitizeClamped(grainJitterDip, 0.0, MaxGrainJitterDip);
        double clampedOpacity = SanitizeClamped(grainOpacity, 0.0, 0.3);
        double effectiveGrainDip = clampedJitter > 0.001 && clampedOpacity > 0.0001
            ? Math.Clamp(clampedJitter * (clampedOpacity / 0.03), 0.0, MaxGrainJitterDip)
            : 0.0;

        if (family == ShaderFamily.LiquidGlass)
        {
            double clampedRefract = SanitizeClamped(refractionDip, 0.0, 28.0);
            double clampedDisp = SanitizeClamped(dispersionDip, 0.0, 8.0);
            double cardKick = isFloatingLayout ? 0.0 : CardBevelKickDip;
            return clampedRefract + clampedDisp * 1.5 + cardKick + effectiveGrainDip;
        }

        return effectiveGrainDip;
    }

    public static double ComputeCombinedOpticalDisplacementPx(
        ShaderFamily family,
        double refractionDip,
        double dispersionDip,
        double grainJitterDip,
        double grainOpacity,
        bool isFloatingLayout,
        float dpiScale)
    {
        double safeDpi = SanitizeDpi(dpiScale);
        return ComputeCombinedOpticalDisplacementDip(
            family,
            refractionDip,
            dispersionDip,
            grainJitterDip,
            grainOpacity,
            isFloatingLayout) * safeDpi;
    }

    /// <summary>
    /// 按真实整数目标尺寸递推单轴模糊支撑（单位：_backPrep 物理像素，含终端采样与逐级双线性足迹）。
    /// </summary>
    public static double ComputeAxisBlurSupportPx(
        int prepAxisPx,
        float dpiScale,
        double blurScale,
        int pyramidDepth,
        bool includePass5)
    {
        if (pyramidDepth <= 0)
        {
            return 1.0;
        }

        int n0 = Math.Max(1, prepAxisPx);
        float safeDpi = SanitizeDpi(dpiScale);
        int preDownLevels = ComputePreDownLevels(safeDpi);
        double residualScale = ComputeResidualScale(safeDpi);
        double s = SanitizeNonNegativeFinite(blurScale, 100.0) * residualScale;

        int p0 = n0;
        int p1 = preDownLevels >= 1 ? Math.Max(1, p0 / 2) : p0;
        int p2 = preDownLevels >= 2 ? Math.Max(1, p1 / 2) : p1;
        int nBase = preDownLevels == 0 ? p0 : (preDownLevels == 1 ? p1 : p2);

        int n1 = Math.Max(1, nBase / 2);
        int n2 = Math.Max(1, n1 / 2);
        int n3 = Math.Max(1, n2 / 2);

        // 终端材质着色器采样纹理时的双线性插值足迹
        double r = 1.0;

        if (pyramidDepth >= 3)
        {
            if (includePass5)
            {
                r = r * ((double)n2 / n1) + (2.0 * 1.15 * s) + 1.0;
            }

            r = r * ((double)n3 / n2) + (2.0 * 1.35 * s) + 1.0;
            r = r * ((double)n2 / n3) + (1.5 * s) + 1.0;
            r = r * ((double)n1 / n2) + (1.25 * s) + 1.0;
            r = r * ((double)nBase / n1) + (1.0 * s) + 1.0;
        }
        else if (pyramidDepth == 2)
        {
            r = r * ((double)n1 / n2) + (1.25 * s) + 1.0;
            r = r * ((double)nBase / n1) + (1.0 * s) + 1.0;
        }
        else
        {
            r = r * ((double)nBase / n1) + (1.0 * s) + 1.0;
        }

        if (preDownLevels >= 2)
        {
            r = r * ((double)p1 / p2) + 0.5 + 1.0;
        }

        if (preDownLevels >= 1)
        {
            r = r * ((double)p0 / p1) + 0.5 + 1.0;
        }

        return r;
    }

    /// <summary>
    /// 维度无关的 96 DPI 三级金字塔模糊支撑全局上界（覆盖全部 N0 >= 64 的 8 个模 8 余数类）。
    /// 对每个余数类首项 N0 ∈ [64..71] 使用精确下采样比例与上采样全局上确界 0.5 求极大值。
    /// </summary>
    public static double ComputeDimensionIndependentSchemaBlurSupportDip(double blurScale, bool includePass5)
    {
        double s = SanitizeNonNegativeFinite(blurScale, 100.0);
        if (s <= 0.0)
        {
            return 1.0;
        }

        double maxSupport = 0.0;

        for (int n0 = MinSchemaReferenceAxisPx; n0 < MinSchemaReferenceAxisPx + 8; n0++)
        {
            int n1 = Math.Max(1, n0 / 2);
            int n2 = Math.Max(1, n1 / 2);
            int n3 = Math.Max(1, n2 / 2);

            double r = 1.0;
            if (includePass5)
            {
                r = r * 0.5 + (2.0 * 1.15 * s) + 1.0;
            }

            r = r * 0.5 + (2.0 * 1.35 * s) + 1.0;
            r = r * ((double)n2 / n3) + (1.5 * s) + 1.0;
            r = r * ((double)n1 / n2) + (1.25 * s) + 1.0;
            r = r * ((double)n0 / n1) + (1.0 * s) + 1.0;

            if (r > maxSupport)
            {
                maxSupport = r;
            }
        }

        return maxSupport;
    }

    /// <summary>
    /// Schema 校验使用的维度无关逻辑 DIP 安全超采样边距。
    /// </summary>
    public static (int OverscanX, int OverscanY) ComputeSchemaSafeOverscanDip(ThemeDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (!RequiresBackdropOverscan(doc))
        {
            return (0, 0);
        }

        double blurRadius = GetNum(doc, "surface.blurRadius", 14.0);
        double blurScale = ComputeBlurScale(blurRadius);
        bool includePass5 = FamilyIncludesPass5(doc.Family);
        double blurSupport = blurRadius > 0.5
            ? ComputeDimensionIndependentSchemaBlurSupportDip(blurScale, includePass5)
            : 1.0;
        double opticalSupport = ComputeCombinedOpticalDisplacementDip(doc);

        int pad = (int)Math.Ceiling(blurSupport + opticalSupport);
        int clamped = Math.Clamp(pad, 4, MaxPhysicalOverscanPx);
        return (clamped, clamped);
    }

    /// <summary>
    /// 布局层基于真实画幅尺寸与 DPI 的物理超采样固定点搜索（上限 256 px）。
    /// </summary>
    public static (int OverscanPxX, int OverscanPxY) ComputeSafeOverscanForSurfacePx(
        ThemeDocument doc,
        float dpiScale,
        int surfaceWidthPx,
        int surfaceHeightPx)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (!RequiresBackdropOverscan(doc))
        {
            return (0, 0);
        }

        float safeDpi = SanitizeDpi(dpiScale);
        int safeW = Math.Max(16, surfaceWidthPx);
        int safeH = Math.Max(16, surfaceHeightPx);

        double blurRadius = GetNum(doc, "surface.blurRadius", 14.0);
        double blurScale = ComputeBlurScale(blurRadius);
        int targetDepth = blurRadius > 0.5 ? 3 : 0;
        bool includePass5 = FamilyIncludesPass5(doc.Family);
        double optPx = ComputeCombinedOpticalDisplacementDip(doc) * safeDpi;

        int chosen = MaxPhysicalOverscanPx;
        for (int candidate = 4; candidate <= MaxPhysicalOverscanPx; candidate++)
        {
            int prepW = safeW + candidate * 2;
            int prepH = safeH + candidate * 2;
            double reqX = optPx + ComputeAxisBlurSupportPx(prepW, safeDpi, blurScale, targetDepth, includePass5);
            double reqY = optPx + ComputeAxisBlurSupportPx(prepH, safeDpi, blurScale, targetDepth, includePass5);
            if (Math.Max(reqX, reqY) <= candidate)
            {
                chosen = candidate;
                break;
            }
        }

        return (chosen, chosen);
    }

    /// <summary>
    /// 运行时根据真实 _backPrep 尺寸与可用物理边距求解安全光学位移预算、金字塔深度与模糊缩放。
    /// </summary>
    public static KawaseRuntimeBudgetResult SolveRuntimeBudget(
        int prepW,
        int prepH,
        float dpiScale,
        double requestedBlurScale,
        bool includePass5,
        double requestedOpticalPx,
        double availableMarginPx)
    {
        float safeDpi = SanitizeDpi(dpiScale);
        double avail = SanitizeNonNegativeFinite(availableMarginPx, 1e6);
        double maxOptAllowed = Math.Max(0.0, avail - 1.0);
        double safeReqOpt = SanitizeNonNegativeFinite(requestedOpticalPx, 1e6);
        double effOpt = Math.Clamp(safeReqOpt, 0.0, maxOptAllowed);
        double remBlur = Math.Max(0.0, avail - effOpt);
        double safeReqBlur = SanitizeNonNegativeFinite(requestedBlurScale, 100.0);

        if (safeReqBlur <= 0.0001)
        {
            return new KawaseRuntimeBudgetResult(0, 0f, (float)effOpt, SkipPass5: true);
        }

        for (int depth = 3; depth >= 1; depth--)
        {
            bool pass5 = depth == 3 && includePass5;
            double zeroSupport = Math.Max(
                ComputeAxisBlurSupportPx(prepW, safeDpi, 0.0, depth, pass5),
                ComputeAxisBlurSupportPx(prepH, safeDpi, 0.0, depth, pass5));

            if (zeroSupport > remBlur)
            {
                continue;
            }

            double fullSupport = Math.Max(
                ComputeAxisBlurSupportPx(prepW, safeDpi, safeReqBlur, depth, pass5),
                ComputeAxisBlurSupportPx(prepH, safeDpi, safeReqBlur, depth, pass5));

            if (fullSupport <= remBlur)
            {
                return new KawaseRuntimeBudgetResult(depth, (float)safeReqBlur, (float)effOpt, SkipPass5: !pass5);
            }

            double lo = 0.0;
            double hi = safeReqBlur;
            for (int iter = 0; iter < 20; iter++)
            {
                double mid = (lo + hi) * 0.5;
                double midSupport = Math.Max(
                    ComputeAxisBlurSupportPx(prepW, safeDpi, mid, depth, pass5),
                    ComputeAxisBlurSupportPx(prepH, safeDpi, mid, depth, pass5));
                if (midSupport <= remBlur)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            return new KawaseRuntimeBudgetResult(depth, (float)lo, (float)effOpt, SkipPass5: !pass5);
        }

        return new KawaseRuntimeBudgetResult(0, 0f, (float)effOpt, SkipPass5: true);
    }

    private static float SanitizeDpi(float dpiScale) =>
        float.IsFinite(dpiScale)
            ? Math.Clamp(dpiScale, (float)MinSupportedDpiScale, (float)MaxSupportedDpiScale)
            : 1.0f;

    private static double SanitizeClamped(double value, double min, double max) =>
        double.IsNaN(value) || double.IsNegativeInfinity(value)
            ? min
            : (double.IsPositiveInfinity(value) ? max : Math.Clamp(value, min, max));

    private static double SanitizeNonNegativeFinite(double value, double maxCap) =>
        !double.IsFinite(value) || value <= 0.0
            ? 0.0
            : Math.Min(value, maxCap);

    private static double GetNum(ThemeDocument doc, string key, double fallback) =>
        doc.Numbers is not null && doc.Numbers.TryGetValue(key, out double v) && double.IsFinite(v) ? v : fallback;
}
