using System.Text;
using System.Text.Json;
using NeonCat.Cli.Validation;
using NeonCat.Contracts;
using NeonCat.ThemeSchema;
using Xunit;

namespace NeonCat.ThemeSchema.Tests;

public sealed class CliValidationTests : IDisposable
{
    private readonly string _tempDir;

    public CliValidationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"neoncat-cli-validation-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void Help_DocumentsAllCommandsAndFlags()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exitCode = Program.Run(["--help"], stdout, stderr);

        Assert.Equal(0, exitCode);
        Assert.True(string.IsNullOrWhiteSpace(stderr.ToString()));
        string help = stdout.ToString();
        Assert.Contains("schema-export", help);
        Assert.Contains("init", help);
        Assert.Contains("validate", help);
        Assert.Contains("inspect", help);
        Assert.Contains("list", help);
        Assert.Contains("diff", help);
        Assert.Contains("--family", help);
        Assert.Contains("--backdrop", help);
    }

    [Fact]
    public void SchemaExport_Unfiltered_ReturnsComplete95ParameterCatalog()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exitCode = Program.Run(["schema-export"], stdout, stderr);

        Assert.Equal(0, exitCode);
        Assert.True(string.IsNullOrWhiteSpace(stderr.ToString()));

        ThemeSchemaExport? export = JsonSerializer.Deserialize(stdout.ToString(), ThemeSchemaJsonContext.Default.ThemeSchemaExport);
        Assert.NotNull(export);
        Assert.Equal(ThemeSchemaRegistry.Parameters.Count, export!.ParameterCount);
        Assert.Equal(export.ParameterCount, export.Parameters.Count);
        Assert.Equal(97, export.ParameterCount);
    }

    [Fact]
    public void SchemaExport_WithFamilyFilter_SupportsBothFlagSyntaxesAndFiltersAccurately()
    {
        // Space-separated syntax: --family LiquidGlass
        ThemeSchemaExport glass = RunSchemaExport(["schema-export", "--family", "LiquidGlass"]);
        // Equals syntax: --family=CrtTerminal
        ThemeSchemaExport crt = RunSchemaExport(["schema-export", "--family=CrtTerminal"]);
        ThemeSchemaExport cyber = RunSchemaExport(["schema-export", "--family=CyberHud"]);
        ThemeSchemaExport vapor = RunSchemaExport(["schema-export", "--family", "VaporSynth"]);
        ThemeSchemaExport nixie = RunSchemaExport(["schema-export", "--family=NixieBrass"]);
        ThemeSchemaExport minimal = RunSchemaExport(["schema-export", "--family", "FrostedMinimal"]);

        foreach (ThemeSchemaExport filtered in new[] { glass, crt, cyber, vapor, nixie, minimal })
        {
            Assert.Equal(filtered.Parameters.Count, filtered.ParameterCount);
            Assert.True(filtered.ParameterCount > 60 && filtered.ParameterCount < 97);
            // Common parameters present in every family
            Assert.Contains(filtered.Parameters, p => p.Key == "surface.opacity");
            Assert.Contains(filtered.Parameters, p => p.Key == "color.panelBg");
            Assert.Contains(filtered.Parameters, p => p.Key == "font.family");
        }

        // LiquidGlass includes refraction/ior/caustic but excludes CRT/Nixie/CyberHud/VaporSynth-only params
        Assert.Contains(glass.Parameters, p => p.Key == "glass.refractionStrength");
        Assert.Contains(glass.Parameters, p => p.Key == "glass.ior");
        Assert.DoesNotContain(glass.Parameters, p => p.Key == "surface.primaryCut");
        Assert.Contains(cyber.Parameters, p => p.Key == "surface.primaryCut");
        Assert.Contains(cyber.Parameters, p => p.Key == "surface.secondaryCut");
        Assert.DoesNotContain(glass.Parameters, p => p.Key == "effects.crtCurvature");
        Assert.DoesNotContain(glass.Parameters, p => p.Key == "effects.cathodeMesh");
        Assert.DoesNotContain(glass.Parameters, p => p.Key == "effects.gridIntensity");

        // CrtTerminal includes crtCurvature/phosphorMask/scanlineIntensity but excludes glass.ior & cathodeMesh
        Assert.Contains(crt.Parameters, p => p.Key == "effects.crtCurvature");
        Assert.Contains(crt.Parameters, p => p.Key == "effects.phosphorMask");
        Assert.Contains(crt.Parameters, p => p.Key == "effects.scanlineIntensity");
        Assert.DoesNotContain(crt.Parameters, p => p.Key == "glass.ior");
        Assert.DoesNotContain(crt.Parameters, p => p.Key == "effects.cathodeMesh");

        // CyberHud includes circuitIntensity & scannerPeriodMs
        Assert.Contains(cyber.Parameters, p => p.Key == "effects.circuitIntensity");
        Assert.Contains(cyber.Parameters, p => p.Key == "effects.scannerPeriodMs");
        Assert.DoesNotContain(cyber.Parameters, p => p.Key == "effects.gridIntensity");

        // VaporSynth includes gridIntensity
        Assert.Contains(vapor.Parameters, p => p.Key == "effects.gridIntensity");
        Assert.DoesNotContain(vapor.Parameters, p => p.Key == "effects.circuitIntensity");

        // NixieBrass includes cathodeMesh & tubeSpecular
        Assert.Contains(nixie.Parameters, p => p.Key == "effects.cathodeMesh");
        Assert.Contains(nixie.Parameters, p => p.Key == "effects.tubeSpecular");
        Assert.DoesNotContain(nixie.Parameters, p => p.Key == "effects.crtCurvature");

        // FrostedMinimal excludes LiquidGlass refraction/ior
        Assert.DoesNotContain(minimal.Parameters, p => p.Key == "glass.refractionStrength");
        Assert.DoesNotContain(minimal.Parameters, p => p.Key == "glass.ior");
    }

    [Theory]
    [InlineData("UnknownFamily")]
    [InlineData("0")]
    [InlineData("999")]
    public void SchemaExport_InvalidFamily_ReturnsExitCode2(string invalidFamily)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exitCode = Program.Run(["schema-export", "--family", invalidFamily], stdout, stderr);

        Assert.Equal(2, exitCode);
        Assert.False(string.IsNullOrWhiteSpace(stderr.ToString()));
    }

    [Fact]
    public void SchemaExport_WithOutOptionEqualsSyntax_WritesFilteredJsonToFile()
    {
        string outPath = Path.Combine(_tempDir, "nested", "crt-schema.json");
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exitCode = Program.Run(["schema-export", "--family=CrtTerminal", $"--out={outPath}"], stdout, stderr);

        Assert.Equal(0, exitCode);
        Assert.True(File.Exists(outPath));
        ThemeSchemaExport? parsed = JsonSerializer.Deserialize(File.ReadAllText(outPath), ThemeSchemaJsonContext.Default.ThemeSchemaExport);
        Assert.NotNull(parsed);
        Assert.Equal(parsed!.Parameters.Count, parsed.ParameterCount);
        Assert.Contains(parsed.Parameters, p => p.Key == "effects.crtCurvature");
    }

    [Fact]
    public void Init_HonorsBackdropAndSupportsBothFlagSyntaxes()
    {
        string outPath = Path.Combine(_tempDir, "cyber-live.json");
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exitCode = Program.Run(
            [
                "init",
                "--family=CyberHud",
                "--backdrop=Live",
                "--id=my_cyber_live",
                "--name", "My Cyber Live",
                "--out", outPath
            ],
            stdout,
            stderr);

        Assert.Equal(0, exitCode);
        Assert.True(string.IsNullOrWhiteSpace(stderr.ToString()));
        Assert.True(File.Exists(outPath));

        ThemeDocument? doc = JsonSerializer.Deserialize(File.ReadAllText(outPath), ThemeSchemaJsonContext.Default.ThemeDocument);
        Assert.NotNull(doc);
        Assert.Equal(ShaderFamily.CyberHud, doc!.Family);
        Assert.Equal(BackdropMode.Live, doc.BackdropMode);
        Assert.Equal("my_cyber_live", doc.Meta.Id);
        Assert.Equal("My Cyber Live", doc.Meta.Name);
        Assert.Empty(ThemeSchemaRegistry.LintFamilyApplicability(doc));

        // Verify generated theme passes strict validate command
        using var valOut = new StringWriter();
        using var valErr = new StringWriter();
        Assert.Equal(0, Program.Run(["validate", outPath], valOut, valErr));
    }

    [Fact]
    public void Init_BackdropNoneToStdout_ProducesValidJson()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exitCode = Program.Run(["init", "--family", "LiquidGlass", "--backdrop", "None", "--id=glass-none"], stdout, stderr);

        Assert.Equal(0, exitCode);
        ThemeDocument? doc = JsonSerializer.Deserialize(stdout.ToString(), ThemeSchemaJsonContext.Default.ThemeDocument);
        Assert.NotNull(doc);
        Assert.Equal(ShaderFamily.LiquidGlass, doc!.Family);
        Assert.Equal(BackdropMode.None, doc.BackdropMode);
        Assert.Equal("glass-none", doc.Meta.Id);
        Assert.Empty(ThemeSchemaRegistry.LintFamilyApplicability(doc));
        Assert.Equal((0, 0), ThemeSchemaRegistry.ComputeSafeOverscanDip(doc));
        doc.Strings["surface.visualPreset"] = "nebulaAurora";
        Assert.Equal(BackdropMode.Procedural, ThemeSchemaRegistry.ResolveBackdropMode(doc));
        var procedural = doc with { BackdropMode = BackdropMode.Procedural };
        Assert.True(ThemeSchemaRegistry.ComputeSafeOverscanDip(doc).OverscanX > 0);
        Assert.Equal(ThemeSchemaRegistry.ComputeSafeOverscanDip(procedural), ThemeSchemaRegistry.ComputeSafeOverscanDip(doc));
        Assert.Equal(KawaseSupportCalculator.ComputeSafeOverscanForSurfacePx(procedural, 2f, 640, 480),
                     KawaseSupportCalculator.ComputeSafeOverscanForSurfacePx(doc, 2f, 640, 480));
    }

    [Theory]
    [InlineData("--backdrop", "Transparent")]
    [InlineData("--backdrop=InvalidMode", null)]
    [InlineData("--backdrop", "0")]
    [InlineData("--family", "NotAFamily")]
    public void Init_InvalidBackdropOrFamily_ReturnsExitCode2(string arg1, string? arg2)
    {
        string[] args = arg2 is null ? ["init", arg1] : ["init", arg1, arg2];
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int exitCode = Program.Run(args, stdout, stderr);

        Assert.Equal(2, exitCode);
        Assert.False(string.IsNullOrWhiteSpace(stderr.ToString()));
    }

    [Fact]
    public void Inspect_ValidTheme_ReportsAccurateMetadataCountsOverscanAndNonDefaultParams()
    {
        ThemeDocument doc = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "inspect_glass", "Inspect Glass");
        doc = doc with
        {
            Meta = doc.Meta with { Author = "NeonCat QA" },
            BackdropMode = BackdropMode.Wallpaper,
            Extensions = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["x-custom.preset"] = "studio",
                ["x-custom.revision"] = "2"
            }
        };
        doc.Numbers["surface.opacity"] = 0.25;
        doc.Flags["glass.adaptiveContrast"] = false;
        doc.Strings["color.panelBg"] = "#0A1020CC";

        string path = WriteThemeFile("inspect_glass.json", doc);

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exitCode = Program.Run(["inspect", path], stdout, stderr);

        Assert.Equal(0, exitCode);
        Assert.True(string.IsNullOrWhiteSpace(stderr.ToString()));

        ThemeInspectSummary? summary = JsonSerializer.Deserialize(stdout.ToString(), CliValidationJsonContext.Default.ThemeInspectSummary);
        Assert.NotNull(summary);
        Assert.Equal("inspect_glass", summary!.ThemeId);
        Assert.Equal("Inspect Glass", summary.Name);
        Assert.Equal("NeonCat QA", summary.Author);
        Assert.Equal("LiquidGlass", summary.Family);
        Assert.Equal("Wallpaper", summary.BackdropMode);
        Assert.True(summary.IsValid);
        Assert.Equal(0, summary.IssueCount);
        Assert.Equal(doc.Numbers.Count, summary.NumberParamCount);
        Assert.Equal(doc.Flags.Count, summary.FlagParamCount);
        Assert.Equal(doc.Strings.Count, summary.StringParamCount);
        Assert.Equal(2, summary.ExtensionCount);
        Assert.True(summary.SafeOverscanPxX > 0);
        Assert.Equal(summary.SafeOverscanPxX, summary.SafeOverscanPxY);
        Assert.Equal(["color.panelBg", "glass.adaptiveContrast", "surface.opacity"], summary.NonDefaultParams);
    }

    [Fact]
    public void Inspect_DefaultTemplate_HasEmptyNonDefaultParams()
    {
        ThemeDocument doc = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.VaporSynth, "default_vapor", "Default Vapor");
        string path = WriteThemeFile("default_vapor.json", doc);

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exitCode = Program.Run(["inspect", path], stdout, stderr);

        Assert.Equal(0, exitCode);
        ThemeInspectSummary? summary = JsonSerializer.Deserialize(stdout.ToString(), CliValidationJsonContext.Default.ThemeInspectSummary);
        Assert.NotNull(summary);
        Assert.True(summary!.IsValid);
        Assert.Empty(summary.NonDefaultParams);
        Assert.Equal(0, summary.SafeOverscanPxX);
        Assert.Equal(0, summary.SafeOverscanPxY);
    }

    [Fact]
    public void Inspect_InvalidTheme_PrintsSummaryAndReturnsExitCode1()
    {
        ThemeDocument doc = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.CyberHud, "invalid_cyber", "Invalid Cyber");
        doc.Numbers["surface.blurRadius"] = 999.0;
        doc.Strings["color.panelBg"] = "not-hex";
        string path = WriteThemeFile("invalid_cyber.json", doc);

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exitCode = Program.Run(["inspect", path], stdout, stderr);

        Assert.Equal(1, exitCode);
        ThemeInspectSummary? summary = JsonSerializer.Deserialize(stdout.ToString(), CliValidationJsonContext.Default.ThemeInspectSummary);
        Assert.NotNull(summary);
        Assert.False(summary!.IsValid);
        Assert.True(summary.IssueCount >= 2);
        Assert.Contains("surface.blurRadius", summary.NonDefaultParams);
        Assert.Contains("color.panelBg", summary.NonDefaultParams);
    }

    [Fact]
    public void Inspect_MissingOrMalformedJson_ReturnsExitCode2()
    {
        string missingPath = Path.Combine(_tempDir, "missing.json");
        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(2, Program.Run(["inspect", missingPath], stdout, stderr));
            Assert.False(string.IsNullOrWhiteSpace(stderr.ToString()));
        }

        string malformedPath = Path.Combine(_tempDir, "malformed.json");
        File.WriteAllText(malformedPath, "{ not valid json", new UTF8Encoding(false));
        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(2, Program.Run(["inspect", malformedPath], stdout, stderr));
            Assert.False(string.IsNullOrWhiteSpace(stderr.ToString()));
        }
    }

    [Fact]
    public void List_ValidThemesDirectory_OutputsDeterministicallySortedSummaryAndReturns0()
    {
        string dir = Path.Combine(_tempDir, "valid-themes");
        Directory.CreateDirectory(dir);

        WriteThemeFileIn(dir, "z_vapor.json", ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.VaporSynth, "vapor_z", "Vapor Z"));
        WriteThemeFileIn(dir, "a_glass.json", ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "glass_a", "Glass A"));
        WriteThemeFileIn(dir, "m_nixie.json", ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.NixieBrass, "nixie_m", "Nixie M"));

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exitCode = Program.Run(["list", dir], stdout, stderr);

        Assert.Equal(0, exitCode);
        Assert.True(string.IsNullOrWhiteSpace(stderr.ToString()));

        ThemeListSummary? summary = JsonSerializer.Deserialize(stdout.ToString(), CliValidationJsonContext.Default.ThemeListSummary);
        Assert.NotNull(summary);
        Assert.Equal(3, summary!.Total);
        Assert.Equal(3, summary.ValidCount);
        Assert.Equal(0, summary.InvalidCount);
        Assert.Equal(["a_glass.json", "m_nixie.json", "z_vapor.json"], summary.Themes.Select(t => t.FileName).ToArray());

        ThemeListEntry first = summary.Themes[0];
        Assert.Equal("glass_a", first.Id);
        Assert.Equal("Glass A", first.Name);
        Assert.Equal("LiquidGlass", first.Family);
        Assert.Equal("Wallpaper", first.BackdropMode);
        Assert.True(first.IsValid);
        Assert.Equal(0, first.ErrorCount);
    }

    [Fact]
    public void List_DirectoryWithInvalidAndMalformedThemes_ReturnsExitCode1()
    {
        string dir = Path.Combine(_tempDir, "mixed-themes");
        Directory.CreateDirectory(dir);

        WriteThemeFileIn(dir, "01_valid.json", ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.CrtTerminal, "crt_ok", "CRT OK"));
        ThemeDocument bad = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.FrostedMinimal, "bad_range", "Bad Range");
        bad.Numbers["surface.opacity"] = 5.0;
        WriteThemeFileIn(dir, "02_bad.json", bad);
        File.WriteAllText(Path.Combine(dir, "03_broken.json"), "{{{", new UTF8Encoding(false));

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exitCode = Program.Run(["list", dir], stdout, stderr);

        Assert.Equal(1, exitCode);
        ThemeListSummary? summary = JsonSerializer.Deserialize(stdout.ToString(), CliValidationJsonContext.Default.ThemeListSummary);
        Assert.NotNull(summary);
        Assert.Equal(3, summary!.Total);
        Assert.Equal(1, summary.ValidCount);
        Assert.Equal(2, summary.InvalidCount);

        ThemeListEntry okEntry = summary.Themes[0];
        Assert.True(okEntry.IsValid);
        Assert.Equal(0, okEntry.ErrorCount);

        ThemeListEntry badEntry = summary.Themes[1];
        Assert.False(badEntry.IsValid);
        Assert.Equal("bad_range", badEntry.Id);
        Assert.True(badEntry.ErrorCount >= 1);

        ThemeListEntry brokenEntry = summary.Themes[2];
        Assert.False(brokenEntry.IsValid);
        Assert.Equal("03_broken.json", brokenEntry.FileName);
        Assert.True(brokenEntry.ErrorCount >= 1);
    }

    [Fact]
    public void List_MissingDirectory_ReturnsExitCode2_AndEmptyDirectoryReturns0()
    {
        string missingDir = Path.Combine(_tempDir, "does-not-exist");
        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(2, Program.Run(["list", missingDir], stdout, stderr));
            Assert.False(string.IsNullOrWhiteSpace(stderr.ToString()));
        }

        string emptyDir = Path.Combine(_tempDir, "empty-dir");
        Directory.CreateDirectory(emptyDir);
        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(0, Program.Run(["list", emptyDir], stdout, stderr));
            ThemeListSummary? summary = JsonSerializer.Deserialize(stdout.ToString(), CliValidationJsonContext.Default.ThemeListSummary);
            Assert.NotNull(summary);
            Assert.Equal(0, summary!.Total);
            Assert.Equal(0, summary.ValidCount);
            Assert.Equal(0, summary.InvalidCount);
            Assert.Empty(summary.Themes);
        }
    }

    [Fact]
    public void Validate_BackwardCompatibility_ValidInvalidAndMissing()
    {
        ThemeDocument valid = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.FrostedMinimal, "val_ok", "Valid");
        string validPath = WriteThemeFile("val_ok.json", valid);

        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(0, Program.Run(["validate", validPath], stdout, stderr));
            ThemeValidationResult? res = JsonSerializer.Deserialize(stdout.ToString(), ThemeSchemaJsonContext.Default.ThemeValidationResult);
            Assert.NotNull(res);
            Assert.True(res!.IsValid);
        }

        ThemeDocument invalid = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.FrostedMinimal, "bad id!", "Invalid");
        string invalidPath = WriteThemeFile("val_bad.json", invalid);
        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(1, Program.Run(["validate", invalidPath], stdout, stderr));
            ThemeValidationResult? res = JsonSerializer.Deserialize(stdout.ToString(), ThemeSchemaJsonContext.Default.ThemeValidationResult);
            Assert.NotNull(res);
            Assert.False(res!.IsValid);
        }

        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(2, Program.Run(["validate", Path.Combine(_tempDir, "nope.json")], stdout, stderr));
        }
    }

    [Fact]
    public void Diff_ReportsChangedParametersAndRejectsMalformedJson()
    {
        ThemeDocument a = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "diff_a", "Diff A");
        ThemeDocument b = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.CyberHud, "diff_b", "Diff B") with
        {
            BackdropMode = BackdropMode.None
        };
        b.Numbers["surface.opacity"] = 0.5;
        string pathA = WriteThemeFile("diff_a.json", a);
        string pathB = WriteThemeFile("diff_b.json", b);

        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(0, Program.Run(["diff", pathA, pathB], stdout, stderr));
            string output = stdout.ToString();
            Assert.Contains("family: LiquidGlass -> CyberHud", output);
            Assert.Contains("backdropMode: Wallpaper -> None", output);
            Assert.Contains("numbers.surface.opacity:", output);
        }

        string brokenPath = Path.Combine(_tempDir, "diff_broken.json");
        File.WriteAllText(brokenPath, "{bad", new UTF8Encoding(false));
        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            Assert.Equal(2, Program.Run(["diff", pathA, brokenPath], stdout, stderr));
        }
    }

    [Fact]
    public void ProceduralOverscan_AppliesToLiquidGlassAndBlurredFrostedOnly()
    {
        ThemeDocument glass = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "proc_glass", "Proc Glass") with
        {
            BackdropMode = BackdropMode.Procedural
        };
        (int gx, int gy) = ThemeSchemaRegistry.ComputeSafeOverscanPx(glass);
        Assert.True(gx > 0 && gx == gy);

        ThemeDocument frostedBlurred = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.FrostedMinimal, "proc_frost", "Proc Frost") with
        {
            BackdropMode = BackdropMode.Procedural
        };
        frostedBlurred.Numbers["surface.blurRadius"] = 12.0;
        (int fx, int fy) = ThemeSchemaRegistry.ComputeSafeOverscanPx(frostedBlurred);
        Assert.True(fx > 0 && fx == fy);

        ThemeDocument frostedFlat = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.FrostedMinimal, "proc_flat", "Proc Flat") with
        {
            BackdropMode = BackdropMode.Procedural
        };
        frostedFlat.Numbers["surface.blurRadius"] = 0.0;
        Assert.Equal((0, 0), ThemeSchemaRegistry.ComputeSafeOverscanPx(frostedFlat));

        ThemeDocument cyber = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.CyberHud, "proc_cyber", "Proc Cyber") with
        {
            BackdropMode = BackdropMode.Procedural
        };
        Assert.Equal((0, 0), ThemeSchemaRegistry.ComputeSafeOverscanPx(cyber));
    }

    [Fact]
    public void FamilyApplicability_SingleSourceOfTruth_AndOptionalLint()
    {
        ThemeParameterSpec? secondaryCut = ThemeSchemaRegistry.Parameters.FirstOrDefault(p => p.Key == "surface.secondaryCut");
        Assert.NotNull(secondaryCut);
        Assert.Equal([ShaderFamily.CyberHud], secondaryCut!.ApplicableFamilies);

        ThemeParameterSpec? pointerSpec = ThemeSchemaRegistry.Parameters.FirstOrDefault(p => p.Key == "glass.pointerSpecular");
        Assert.NotNull(pointerSpec);
        Assert.Equal([ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal, ShaderFamily.CyberHud, ShaderFamily.HoloChrome], pointerSpec!.ApplicableFamilies);

        ThemeParameterSpec? glowSpec = ThemeSchemaRegistry.Parameters.FirstOrDefault(p => p.Key == "effects.materialGlow");
        Assert.NotNull(glowSpec);
        Assert.Equal(
            [ShaderFamily.CyberHud, ShaderFamily.VaporSynth, ShaderFamily.NixieBrass, ShaderFamily.CrtTerminal,
             ShaderFamily.Thermal, ShaderFamily.NeonSign, ShaderFamily.SegmentLcd, ShaderFamily.Glitch, ShaderFamily.HoloChrome, ShaderFamily.AutoCluster],
            glowSpec!.ApplicableFamilies);

        ThemeDocument crt = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.CrtTerminal, "crt_lint", "CRT Lint");
        ThemeValidationResult defaultValidation = ThemeSchemaRegistry.ValidateDocument(crt);
        Assert.True(defaultValidation.IsValid);
        Assert.Empty(defaultValidation.Issues);

        IReadOnlyList<ThemeValidationIssue> lintWarnings = ThemeSchemaRegistry.LintFamilyApplicability(crt);
        Assert.NotEmpty(lintWarnings);
        Assert.All(lintWarnings, w =>
        {
            Assert.False(w.IsError);
            Assert.Equal("INAPPLICABLE_FAMILY_PARAM", w.Code);
        });

        string crtPath = WriteThemeFile("crt_lint.json", crt);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        Assert.Equal(0, Program.Run(["validate", "--lint-family", crtPath], stdout, stderr));
        ThemeValidationResult? cliRes = JsonSerializer.Deserialize(stdout.ToString(), ThemeSchemaJsonContext.Default.ThemeValidationResult);
        Assert.NotNull(cliRes);
        Assert.True(cliRes!.IsValid);
        Assert.NotEmpty(cliRes.Issues);
        Assert.All(cliRes.Issues, i => Assert.False(i.IsError));
    }

    [Fact]
    public void SemanticSceneDocument_AlertBannerEntries_IsBackwardCompatible()
    {
        var legacyDoc = new SemanticSceneDocument(
            1, 100, "liquid_glass_aurora", PanelOrientation.Vertical, GaugeVisualMode.Bar,
            true, 260, null, Array.Empty<SemanticMetricGroup>(), ["CPU High"]);
        string legacyJson = JsonSerializer.Serialize(legacyDoc, NeonCatSceneAndControlJsonContext.Default.SemanticSceneDocument);
        Assert.DoesNotContain("alertBannerEntries", legacyJson);

        SemanticSceneDocument? roundTrippedLegacy = JsonSerializer.Deserialize(legacyJson, NeonCatSceneAndControlJsonContext.Default.SemanticSceneDocument);
        Assert.NotNull(roundTrippedLegacy);
        Assert.Null(roundTrippedLegacy!.AlertBannerEntries);

        var structuredDoc = legacyDoc with
        {
            AlertBannerEntries =
            [
                new SemanticAlertBanner("MEM Warn", AlertSeverity.Warning, NewlyTriggered: true),
                new SemanticAlertBanner("CPU Crit", AlertSeverity.Critical, NewlyTriggered: false)
            ]
        };
        string structuredJson = JsonSerializer.Serialize(structuredDoc, NeonCatSceneAndControlJsonContext.Default.SemanticSceneDocument);
        Assert.Contains("alertBannerEntries", structuredJson);

        SemanticSceneDocument? roundTrippedStructured = JsonSerializer.Deserialize(structuredJson, NeonCatSceneAndControlJsonContext.Default.SemanticSceneDocument);
        Assert.NotNull(roundTrippedStructured);
        Assert.Equal(2, roundTrippedStructured!.AlertBannerEntries!.Count);
        Assert.Equal(AlertSeverity.Warning, roundTrippedStructured.AlertBannerEntries[0].Severity);
        Assert.True(roundTrippedStructured.AlertBannerEntries[0].NewlyTriggered);
    }

    private static ThemeSchemaExport RunSchemaExport(string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exitCode = Program.Run(args, stdout, stderr);
        Assert.True(exitCode == 0, $"schema-export failed (exit={exitCode}): {stderr}");
        ThemeSchemaExport? parsed = JsonSerializer.Deserialize(stdout.ToString(), ThemeSchemaJsonContext.Default.ThemeSchemaExport);
        Assert.NotNull(parsed);
        return parsed!;
    }

    private string WriteThemeFile(string fileName, ThemeDocument doc) =>
        WriteThemeFileIn(_tempDir, fileName, doc);

    private static string WriteThemeFileIn(string directory, string fileName, ThemeDocument doc)
    {
        string path = Path.Combine(directory, fileName);
        string json = JsonSerializer.Serialize(doc, ThemeSchemaJsonContext.Default.ThemeDocument);
        File.WriteAllText(path, json, new UTF8Encoding(false));
        return path;
    }

    [Fact]
    public void ValidateJson_RejectsUnmappedMembers_ControlChars_WhitespaceString_AndNullMeta()
    {
        ThemeDocument baseDoc = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "strict_meta", "Strict Meta");
        string validJson = JsonSerializer.Serialize(baseDoc, ThemeSchemaJsonContext.Default.ThemeDocument);

        string unmappedJson = validJson.TrimEnd() + "\n";
        int lastBrace = unmappedJson.LastIndexOf('}');
        unmappedJson = unmappedJson[..lastBrace] + ", \"unknownField\": 123\n}";
        ThemeValidationResult resUnmapped = ThemeSchemaRegistry.ValidateJson(Encoding.UTF8.GetBytes(unmappedJson));
        Assert.False(resUnmapped.IsValid);
        Assert.Contains(resUnmapped.Issues, i => i.Code == "DESERIALIZE_ERROR");

        string nullMetaJson = "{\"meta\":null,\"family\":\"LiquidGlass\",\"backdropMode\":\"None\",\"numbers\":{},\"flags\":{},\"strings\":{}}";
        ThemeValidationResult resNullMeta = ThemeSchemaRegistry.ValidateJson(Encoding.UTF8.GetBytes(nullMetaJson));
        Assert.False(resNullMeta.IsValid);
        Assert.Contains(resNullMeta.Issues, i => i.Code == "INVALID_META_NAME");
        Assert.Contains(resNullMeta.Issues, i => i.Code == "INVALID_META_AUTHOR");
        Assert.Contains(resNullMeta.Issues, i => i.Code == "INVALID_META_VERSION");

        ThemeDocument multilineDesc = baseDoc with
        {
            Meta = baseDoc.Meta with { Description = "Line 1\r\nLine 2\tOk" }
        };
        Assert.True(ThemeSchemaRegistry.ValidateDocument(multilineDesc).IsValid);

        ThemeDocument badChars = baseDoc with
        {
            Meta = baseDoc.Meta with { Author = "Bad\u0007Author", Description = "Bad\0Desc" },
            Strings = new Dictionary<string, string>(baseDoc.Strings, StringComparer.Ordinal) { ["font.family"] = "   " }
        };
        ThemeValidationResult resBad = ThemeSchemaRegistry.ValidateDocument(badChars);
        Assert.False(resBad.IsValid);
        Assert.Contains(resBad.Issues, i => i.Code == "INVALID_META_AUTHOR");
        Assert.Contains(resBad.Issues, i => i.Code == "INVALID_META_DESCRIPTION");
        Assert.Contains(resBad.Issues, i => i.Code == "EMPTY_STRING_VALUE");
    }

    [Fact]
    public void CliValidation_EnforcesPreReadSizeLimit_AndDetectsZeroFalseDiffs()
    {
        string oversized = Path.Combine(_tempDir, "oversized.json");
        File.WriteAllBytes(oversized, new byte[ThemeSchemaRegistry.MaxJsonBytes + 1]);

        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            int rc = Program.Run(["validate", oversized], stdout, stderr);
            Assert.Equal(1, rc);
            ThemeValidationResult? parsed = JsonSerializer.Deserialize(stdout.ToString(), ThemeSchemaJsonContext.Default.ThemeValidationResult);
            Assert.NotNull(parsed);
            Assert.False(parsed!.IsValid);
            Assert.Contains(parsed.Issues, i => i.Code == "SIZE_LIMIT");
        }

        string listDir = Path.Combine(_tempDir, "list-dir");
        Directory.CreateDirectory(listDir);
        WriteThemeFileIn(listDir, "ok.json", ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "ok_theme", "Ok Theme"));
        File.WriteAllBytes(Path.Combine(listDir, "too_big.json"), new byte[ThemeSchemaRegistry.MaxJsonBytes + 1]);

        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            int rc = Program.Run(["list", listDir], stdout, stderr);
            Assert.Equal(1, rc);
            Assert.Contains("too_big.json", stdout.ToString());
            Assert.Contains("ok_theme", stdout.ToString());
        }

        ThemeDocument aDoc = ThemeSchemaRegistry.CreateDefaultTemplate(ShaderFamily.LiquidGlass, "diff_a", "Diff A") with
        {
            Numbers = new Dictionary<string, double>(StringComparer.Ordinal),
            Flags = new Dictionary<string, bool>(StringComparer.Ordinal)
        };
        ThemeDocument bDoc = aDoc with
        {
            Numbers = new Dictionary<string, double>(StringComparer.Ordinal) { ["surface.blurRadius"] = 0.0 },
            Flags = new Dictionary<string, bool>(StringComparer.Ordinal) { ["effects.tintEnabled"] = false }
        };
        string pathA = WriteThemeFile("diff_a.json", aDoc);
        string pathB = WriteThemeFile("diff_b.json", bDoc);

        using (var stdout = new StringWriter())
        using (var stderr = new StringWriter())
        {
            int rc = Program.Run(["diff", pathA, pathB], stdout, stderr);
            Assert.Equal(0, rc);
            string diffOut = stdout.ToString();
            Assert.Contains("numbers.surface.blurRadius: <absent> -> 0", diffOut);
            Assert.Contains("flags.effects.tintEnabled: <absent> -> False", diffOut);
        }
    }
}
