using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NeonCat.ThemeSchema;

namespace NeonCat.Cli.Validation;

public sealed record ThemeInspectSummary(
    string ThemeId,
    string Name,
    string Author,
    string Family,
    string BackdropMode,
    bool IsValid,
    int IssueCount,
    int NumberParamCount,
    int FlagParamCount,
    int StringParamCount,
    int ExtensionCount,
    int SafeOverscanPxX,
    int SafeOverscanPxY,
    IReadOnlyList<string> NonDefaultParams);

public sealed record ThemeListEntry(
    string FileName,
    string Id,
    string Name,
    string Family,
    string BackdropMode,
    bool IsValid,
    int ErrorCount);

public sealed record ThemeListSummary(
    int Total,
    int ValidCount,
    int InvalidCount,
    IReadOnlyList<ThemeListEntry> Themes);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true,
    MaxDepth = 10)]
[JsonSerializable(typeof(ThemeInspectSummary))]
[JsonSerializable(typeof(ThemeListEntry))]
[JsonSerializable(typeof(ThemeListSummary))]
public sealed partial class CliValidationJsonContext : JsonSerializerContext
{
}

public static class Program
{
    private static readonly Dictionary<string, ThemeParameterSpec> ParametersByKey =
        ThemeSchemaRegistry.Parameters.ToDictionary(p => p.Key, StringComparer.Ordinal);

    private static readonly Dictionary<string, ShaderFamily[]> FamilySpecificParameters = new(StringComparer.Ordinal)
    {
        // LiquidGlass optical lens & adaptive contrast parameters
        ["glass.refractionStrength"] = [ShaderFamily.LiquidGlass],
        ["glass.dispersionStrength"] = [ShaderFamily.LiquidGlass],
        ["glass.bevelWidth"] = [ShaderFamily.LiquidGlass],
        ["glass.tintOpacity"] = [ShaderFamily.LiquidGlass],
        ["glass.adaptiveContrast"] = [ShaderFamily.LiquidGlass],
        ["glass.layout"] = [ShaderFamily.LiquidGlass],
        ["glass.textVibrancy"] = [ShaderFamily.LiquidGlass],
        ["glass.ior"] = [ShaderFamily.LiquidGlass],
        ["glass.clearCenterRatio"] = [ShaderFamily.LiquidGlass],
        ["glass.fogStrength"] = [ShaderFamily.LiquidGlass],
        ["glass.causticStrength"] = [ShaderFamily.LiquidGlass],
        ["glass.counterHighlight"] = [ShaderFamily.LiquidGlass],
        ["glass.adaptiveContrastStrength"] = [ShaderFamily.LiquidGlass],

        // Shared optical parameters used by subset of shader families
        ["glass.saturationBoost"] = [ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal],
        ["glass.squircleExponent"] = [ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal],
        ["glass.pointerSpecular"] = [ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal, ShaderFamily.CyberHud],
        ["glass.pointerLightStrength"] = [ShaderFamily.LiquidGlass, ShaderFamily.FrostedMinimal, ShaderFamily.CyberHud],

        // Material family-specific effect uniforms
        ["effects.cathodeMesh"] = [ShaderFamily.NixieBrass],
        ["effects.tubeSpecular"] = [ShaderFamily.NixieBrass],
        ["effects.phosphorMask"] = [ShaderFamily.CrtTerminal],
        ["effects.crtCurvature"] = [ShaderFamily.CrtTerminal],
        ["effects.scanlineIntensity"] = [ShaderFamily.CrtTerminal],
        ["effects.flickerStrength"] = [ShaderFamily.CrtTerminal, ShaderFamily.NixieBrass],
        ["effects.metalBrush"] = [ShaderFamily.CyberHud, ShaderFamily.NixieBrass],
        ["effects.circuitIntensity"] = [ShaderFamily.CyberHud],
        ["effects.scannerPeriodMs"] = [ShaderFamily.CyberHud],
        ["effects.gridIntensity"] = [ShaderFamily.VaporSynth],
        ["effects.materialGlow"] = [ShaderFamily.CyberHud, ShaderFamily.VaporSynth, ShaderFamily.NixieBrass, ShaderFamily.CrtTerminal]
    };

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        return Run(args, Console.Out, Console.Error);
    }

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp(stdout);
            return 0;
        }

        string cmd = args[0].ToLowerInvariant();
        return cmd switch
        {
            "schema-export" => HandleSchemaExport(args, stdout, stderr),
            "init" => HandleInit(args, stdout, stderr),
            "validate" => HandleValidate(args, stdout, stderr),
            "inspect" => HandleInspect(args, stdout, stderr),
            "list" => HandleList(args, stdout, stderr),
            "diff" => HandleDiff(args, stdout, stderr),
            _ => Unknown(args[0], stdout, stderr)
        };
    }

    private static int HandleSchemaExport(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ShaderFamily? familyFilter = null;
        string? outPath = null;

        for (int i = 1; i < args.Length; i++)
        {
            SplitOptionToken(args[i], out string flagName, out string? inlineValue);
            if (IsFlag(flagName, "--family"))
            {
                if (!TryReadOptionValue(args, ref i, "--family", inlineValue, out string? famStr, out string? error))
                {
                    stderr.WriteLine(error);
                    return 2;
                }

                if (!TryParseEnumName(famStr, out ShaderFamily parsedFamily))
                {
                    stderr.WriteLine($"Unknown shader family '{famStr}'. Expected one of: {string.Join(", ", Enum.GetNames<ShaderFamily>())}.");
                    return 2;
                }

                familyFilter = parsedFamily;
            }
            else if (IsFlag(flagName, "--out"))
            {
                if (!TryReadOptionValue(args, ref i, "--out", inlineValue, out outPath, out string? error))
                {
                    stderr.WriteLine(error);
                    return 2;
                }
            }
            else
            {
                stderr.WriteLine($"Unknown option '{args[i]}' for command 'schema-export'.");
                return 2;
            }
        }

        ThemeSchemaExport export = ThemeSchemaRegistry.ExportSchema();
        if (familyFilter.HasValue)
        {
            ShaderFamily targetFamily = familyFilter.Value;
            var filtered = new List<ThemeParameterSpec>(export.Parameters.Count);
            foreach (ThemeParameterSpec spec in export.Parameters)
            {
                if (IsParameterApplicableToFamily(spec, targetFamily))
                {
                    filtered.Add(spec);
                }
            }

            export = new ThemeSchemaExport(
                export.SchemaVersion,
                filtered.Count,
                export.MaxOverscanPxBudget,
                filtered);
        }

        string json = JsonSerializer.Serialize(export, ThemeSchemaJsonContext.Default.ThemeSchemaExport);
        if (!string.IsNullOrWhiteSpace(outPath))
        {
            WriteUtf8File(outPath, json);
            stdout.WriteLine($"Exported {export.ParameterCount} parameters to {outPath}");
        }
        else
        {
            stdout.WriteLine(json);
        }

        return 0;
    }

    private static int HandleInit(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ShaderFamily family = ShaderFamily.LiquidGlass;
        BackdropMode? backdropOverride = null;
        string id = "custom-theme";
        string name = "NeonCat Custom Theme";
        string? outPath = null;

        for (int i = 1; i < args.Length; i++)
        {
            SplitOptionToken(args[i], out string flagName, out string? inlineValue);
            if (IsFlag(flagName, "--family"))
            {
                if (!TryReadOptionValue(args, ref i, "--family", inlineValue, out string? famStr, out string? error))
                {
                    stderr.WriteLine(error);
                    return 2;
                }

                if (!TryParseEnumName(famStr, out ShaderFamily parsedFamily))
                {
                    stderr.WriteLine($"Unknown shader family '{famStr}'. Expected one of: {string.Join(", ", Enum.GetNames<ShaderFamily>())}.");
                    return 2;
                }

                family = parsedFamily;
            }
            else if (IsFlag(flagName, "--backdrop"))
            {
                if (!TryReadOptionValue(args, ref i, "--backdrop", inlineValue, out string? backdropStr, out string? error))
                {
                    stderr.WriteLine(error);
                    return 2;
                }

                if (!TryParseEnumName(backdropStr, out BackdropMode parsedBackdrop))
                {
                    stderr.WriteLine($"Invalid backdrop mode '{backdropStr}'. Expected one of: {string.Join(", ", Enum.GetNames<BackdropMode>())}.");
                    return 2;
                }

                backdropOverride = parsedBackdrop;
            }
            else if (IsFlag(flagName, "--id"))
            {
                if (!TryReadOptionValue(args, ref i, "--id", inlineValue, out string? idArg, out string? error))
                {
                    stderr.WriteLine(error);
                    return 2;
                }

                id = idArg!;
            }
            else if (IsFlag(flagName, "--name"))
            {
                if (!TryReadOptionValue(args, ref i, "--name", inlineValue, out string? nameArg, out string? error))
                {
                    stderr.WriteLine(error);
                    return 2;
                }

                name = nameArg!;
            }
            else if (IsFlag(flagName, "--out"))
            {
                if (!TryReadOptionValue(args, ref i, "--out", inlineValue, out outPath, out string? error))
                {
                    stderr.WriteLine(error);
                    return 2;
                }
            }
            else
            {
                stderr.WriteLine($"Unknown option '{args[i]}' for command 'init'.");
                return 2;
            }
        }

        ThemeDocument doc = ThemeSchemaRegistry.CreateDefaultTemplate(family, id, name);
        if (backdropOverride.HasValue)
        {
            doc = doc with { BackdropMode = backdropOverride.Value };
        }

        string json = JsonSerializer.Serialize(doc, ThemeSchemaJsonContext.Default.ThemeDocument);

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            WriteUtf8File(outPath, json);
            stdout.WriteLine($"Initialized {family} theme template at {outPath}");
        }
        else
        {
            stdout.WriteLine(json);
        }

        return 0;
    }

    private static int HandleValidate(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (!TryResolveSinglePathArg(args, "--theme", out string? filePath, out string? error))
        {
            stderr.WriteLine(error ?? "Usage: NeonCat.Cli.Validation validate <theme.json>");
            return 2;
        }

        if (!File.Exists(filePath))
        {
            stderr.WriteLine($"Theme file not found: '{filePath}'. Usage: NeonCat.Cli.Validation validate <theme.json>");
            return 2;
        }

        byte[] bytes = File.ReadAllBytes(filePath);
        ThemeValidationResult result = ThemeSchemaRegistry.ValidateJson(bytes);
        stdout.WriteLine(JsonSerializer.Serialize(result, ThemeSchemaJsonContext.Default.ThemeValidationResult));
        return result.IsValid ? 0 : 1;
    }

    private static int HandleInspect(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (!TryResolveSinglePathArg(args, "--theme", out string? filePath, out string? error))
        {
            stderr.WriteLine(error ?? "Usage: NeonCat.Cli.Validation inspect <theme.json>");
            return 2;
        }

        if (!File.Exists(filePath))
        {
            stderr.WriteLine($"Theme file not found: '{filePath}'.");
            return 2;
        }

        byte[] bytes;
        try
        {
            var fileInfo = new FileInfo(filePath);
            if (fileInfo.Length == 0 || fileInfo.Length > ThemeSchemaRegistry.MaxJsonBytes)
            {
                stderr.WriteLine($"Theme file '{filePath}' length {fileInfo.Length} is empty or exceeds max limit {ThemeSchemaRegistry.MaxJsonBytes} bytes.");
                return 2;
            }

            bytes = File.ReadAllBytes(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine($"Failed to read theme file '{filePath}': {ex.Message}");
            return 2;
        }

        ThemeDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize(bytes, ThemeSchemaJsonContext.Default.ThemeDocument);
        }
        catch (JsonException ex)
        {
            stderr.WriteLine($"Malformed theme JSON in '{filePath}': {ex.Message}");
            return 2;
        }

        if (doc is null)
        {
            stderr.WriteLine($"Theme JSON in '{filePath}' deserialized to null.");
            return 2;
        }

        ThemeValidationResult validation = ThemeSchemaRegistry.ValidateJson(bytes);
        List<string> nonDefaultParams = ComputeNonDefaultParams(doc);

        var summary = new ThemeInspectSummary(
            ThemeId: doc.Meta?.Id ?? string.Empty,
            Name: doc.Meta?.Name ?? string.Empty,
            Author: doc.Meta?.Author ?? string.Empty,
            Family: doc.Family.ToString(),
            BackdropMode: doc.BackdropMode.ToString(),
            IsValid: validation.IsValid,
            IssueCount: validation.Issues.Count,
            NumberParamCount: doc.Numbers?.Count ?? 0,
            FlagParamCount: doc.Flags?.Count ?? 0,
            StringParamCount: doc.Strings?.Count ?? 0,
            ExtensionCount: doc.Extensions?.Count ?? 0,
            SafeOverscanPxX: validation.ComputedSafeOverscanPxX,
            SafeOverscanPxY: validation.ComputedSafeOverscanPxY,
            NonDefaultParams: nonDefaultParams);

        stdout.WriteLine(JsonSerializer.Serialize(summary, CliValidationJsonContext.Default.ThemeInspectSummary));
        return validation.IsValid ? 0 : 1;
    }

    private static int HandleList(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (!TryResolveSinglePathArg(args, "--themes-dir", out string? dirPath, out string? error))
        {
            stderr.WriteLine(error ?? "Usage: NeonCat.Cli.Validation list <themes-dir>");
            return 2;
        }

        if (!Directory.Exists(dirPath))
        {
            stderr.WriteLine($"Themes directory not found: '{dirPath}'.");
            return 2;
        }

        string[] files = Directory.GetFiles(dirPath, "*.json", SearchOption.TopDirectoryOnly);
        Array.Sort(files, static (a, b) =>
        {
            string nameA = Path.GetFileName(a);
            string nameB = Path.GetFileName(b);
            int cmp = StringComparer.OrdinalIgnoreCase.Compare(nameA, nameB);
            return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(nameA, nameB);
        });

        var entries = new List<ThemeListEntry>(files.Length);
        int validCount = 0;

        foreach (string file in files)
        {
            string fileName = Path.GetFileName(file);
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                entries.Add(new ThemeListEntry(
                    FileName: fileName,
                    Id: string.Empty,
                    Name: string.Empty,
                    Family: string.Empty,
                    BackdropMode: string.Empty,
                    IsValid: false,
                    ErrorCount: 1));
                stderr.WriteLine($"Warning: failed to read '{fileName}': {ex.Message}");
                continue;
            }

            ThemeValidationResult validation = ThemeSchemaRegistry.ValidateJson(bytes);
            ThemeDocument? doc = null;
            if (bytes.Length > 0 && bytes.Length <= ThemeSchemaRegistry.MaxJsonBytes)
            {
                try
                {
                    doc = JsonSerializer.Deserialize(bytes, ThemeSchemaJsonContext.Default.ThemeDocument);
                }
                catch (JsonException)
                {
                    doc = null;
                }
            }

            int errorCount = 0;
            for (int i = 0; i < validation.Issues.Count; i++)
            {
                if (validation.Issues[i].IsError)
                {
                    errorCount++;
                }
            }

            if (validation.IsValid)
            {
                validCount++;
            }

            entries.Add(new ThemeListEntry(
                FileName: fileName,
                Id: doc?.Meta?.Id ?? string.Empty,
                Name: doc?.Meta?.Name ?? string.Empty,
                Family: doc is not null ? doc.Family.ToString() : string.Empty,
                BackdropMode: doc is not null ? doc.BackdropMode.ToString() : string.Empty,
                IsValid: validation.IsValid,
                ErrorCount: errorCount));
        }

        int invalidCount = entries.Count - validCount;
        var summary = new ThemeListSummary(
            Total: entries.Count,
            ValidCount: validCount,
            InvalidCount: invalidCount,
            Themes: entries);

        stdout.WriteLine(JsonSerializer.Serialize(summary, CliValidationJsonContext.Default.ThemeListSummary));
        return invalidCount == 0 ? 0 : 1;
    }

    private static int HandleDiff(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length < 3 || !File.Exists(args[1]) || !File.Exists(args[2]))
        {
            stderr.WriteLine("Usage: NeonCat.Cli.Validation diff <base.json> <target.json>");
            return 2;
        }

        ThemeDocument? a;
        ThemeDocument? b;
        try
        {
            a = JsonSerializer.Deserialize(File.ReadAllBytes(args[1]), ThemeSchemaJsonContext.Default.ThemeDocument);
            b = JsonSerializer.Deserialize(File.ReadAllBytes(args[2]), ThemeSchemaJsonContext.Default.ThemeDocument);
        }
        catch (JsonException ex)
        {
            stderr.WriteLine($"Failed to parse one or both theme files: {ex.Message}");
            return 2;
        }

        if (a is null || b is null)
        {
            stderr.WriteLine("Failed to parse one or both theme files.");
            return 2;
        }

        int diffs = 0;
        if (a.Family != b.Family) { stdout.WriteLine($"family: {a.Family} -> {b.Family}"); diffs++; }
        if (a.BackdropMode != b.BackdropMode) { stdout.WriteLine($"backdropMode: {a.BackdropMode} -> {b.BackdropMode}"); diffs++; }

        Dictionary<string, double> aNums = a.Numbers ?? new Dictionary<string, double>(StringComparer.Ordinal);
        Dictionary<string, double> bNums = b.Numbers ?? new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (string k in aNums.Keys.Union(bNums.Keys, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            aNums.TryGetValue(k, out double va);
            bNums.TryGetValue(k, out double vb);
            if (Math.Abs(va - vb) > 1e-6) { stdout.WriteLine($"numbers.{k}: {va} -> {vb}"); diffs++; }
        }

        Dictionary<string, bool> aFlags = a.Flags ?? new Dictionary<string, bool>(StringComparer.Ordinal);
        Dictionary<string, bool> bFlags = b.Flags ?? new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (string k in aFlags.Keys.Union(bFlags.Keys, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            aFlags.TryGetValue(k, out bool va);
            bFlags.TryGetValue(k, out bool vb);
            if (va != vb) { stdout.WriteLine($"flags.{k}: {va} -> {vb}"); diffs++; }
        }

        Dictionary<string, string> aStrings = a.Strings ?? new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, string> bStrings = b.Strings ?? new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string k in aStrings.Keys.Union(bStrings.Keys, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            aStrings.TryGetValue(k, out string? va);
            bStrings.TryGetValue(k, out string? vb);
            if (!string.Equals(va, vb, StringComparison.Ordinal)) { stdout.WriteLine($"strings.{k}: {va} -> {vb}"); diffs++; }
        }

        stdout.WriteLine($"Total differences: {diffs}");
        return 0;
    }

    private static bool IsParameterApplicableToFamily(ThemeParameterSpec spec, ShaderFamily family)
    {
        if (spec.ApplicableFamilies is { Count: > 0 })
        {
            for (int i = 0; i < spec.ApplicableFamilies.Count; i++)
            {
                if (spec.ApplicableFamilies[i] == family)
                {
                    return true;
                }
            }

            return false;
        }

        if (FamilySpecificParameters.TryGetValue(spec.Key, out ShaderFamily[]? allowed))
        {
            for (int i = 0; i < allowed.Length; i++)
            {
                if (allowed[i] == family)
                {
                    return true;
                }
            }

            return false;
        }

        return true;
    }

    private static List<string> ComputeNonDefaultParams(ThemeDocument doc)
    {
        var changed = new HashSet<string>(StringComparer.Ordinal);

        if (doc.Numbers is not null)
        {
            foreach (var (key, value) in doc.Numbers)
            {
                if (!ParametersByKey.TryGetValue(key, out ThemeParameterSpec? spec) ||
                    !spec.DefaultNumber.HasValue ||
                    !double.IsFinite(value) ||
                    Math.Abs(value - spec.DefaultNumber.Value) > 1e-6)
                {
                    changed.Add(key);
                }
            }
        }

        if (doc.Flags is not null)
        {
            foreach (var (key, value) in doc.Flags)
            {
                if (!ParametersByKey.TryGetValue(key, out ThemeParameterSpec? spec) ||
                    !spec.DefaultBool.HasValue ||
                    value != spec.DefaultBool.Value)
                {
                    changed.Add(key);
                }
            }
        }

        if (doc.Strings is not null)
        {
            foreach (var (key, value) in doc.Strings)
            {
                if (!ParametersByKey.TryGetValue(key, out ThemeParameterSpec? spec) ||
                    !string.Equals(value, spec.DefaultString, StringComparison.Ordinal))
                {
                    changed.Add(key);
                }
            }
        }

        var result = new List<string>(changed);
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    private static bool TryResolveSinglePathArg(string[] args, string optionalFlag, out string? path, out string? error)
    {
        path = null;
        error = null;

        if (args.Length < 2)
        {
            return false;
        }

        for (int i = 1; i < args.Length; i++)
        {
            SplitOptionToken(args[i], out string flagName, out string? inlineValue);
            if (IsFlag(flagName, optionalFlag))
            {
                if (!TryReadOptionValue(args, ref i, optionalFlag, inlineValue, out path, out error))
                {
                    return false;
                }
            }
            else if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Unknown option '{args[i]}'.";
                return false;
            }
            else if (path is null)
            {
                path = args[i];
            }
            else
            {
                error = $"Unexpected extra argument '{args[i]}'.";
                return false;
            }
        }

        return !string.IsNullOrWhiteSpace(path);
    }

    private static void SplitOptionToken(string token, out string flagName, out string? inlineValue)
    {
        int eq = token.IndexOf('=');
        if (eq > 0 && token.StartsWith("--", StringComparison.Ordinal))
        {
            flagName = token[..eq];
            inlineValue = token[(eq + 1)..];
        }
        else
        {
            flagName = token;
            inlineValue = null;
        }
    }

    private static bool IsFlag(string candidate, string flag) =>
        string.Equals(candidate, flag, StringComparison.OrdinalIgnoreCase);

    private static bool TryReadOptionValue(
        string[] args,
        ref int index,
        string flag,
        string? inlineValue,
        out string? value,
        out string? error)
    {
        if (inlineValue is not null)
        {
            if (string.IsNullOrWhiteSpace(inlineValue))
            {
                value = null;
                error = $"Option '{flag}' requires a non-empty value.";
                return false;
            }

            value = inlineValue;
            error = null;
            return true;
        }

        if (index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1]))
        {
            value = null;
            error = $"Option '{flag}' requires a value.";
            return false;
        }

        value = args[++index];
        error = null;
        return true;
    }

    private static bool TryParseEnumName<TEnum>(string? raw, out TEnum value)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = default;
            return false;
        }

        string trimmed = raw.Trim();
        if (trimmed.Length == 0 || char.IsDigit(trimmed[0]) || trimmed[0] is '+' or '-')
        {
            value = default;
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out value) && Enum.IsDefined(value);
    }

    private static void WriteUtf8File(string outPath, string content)
    {
        string fullPath = Path.GetFullPath(outPath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(fullPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static int Unknown(string cmd, TextWriter stdout, TextWriter stderr)
    {
        stderr.WriteLine($"Unknown command: {cmd}");
        PrintHelp(stdout);
        return 2;
    }

    private static void PrintHelp(TextWriter stdout)
    {
        stdout.WriteLine("NeonCat.Cli.Validation (MIT OpenSpec, Zero Renderer Dependency)");
        stdout.WriteLine("Options accept both '--flag value' and '--flag=value' syntax.");
        stdout.WriteLine("Commands:");
        stdout.WriteLine("  schema-export [--family LiquidGlass|CyberHud|VaporSynth|NixieBrass|CrtTerminal|FrostedMinimal] [--out <file>]");
        stdout.WriteLine("  init [--family LiquidGlass|CyberHud|VaporSynth|NixieBrass|CrtTerminal|FrostedMinimal] [--backdrop None|Procedural|Wallpaper|Live] [--id <id>] [--name <name>] [--out <file>]");
        stdout.WriteLine("  validate <theme.json>");
        stdout.WriteLine("  inspect <theme.json>");
        stdout.WriteLine("  list <themes-dir>");
        stdout.WriteLine("  diff <base.json> <target.json>");
    }
}
