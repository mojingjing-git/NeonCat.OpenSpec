using System.Text;
using System.Text.Json;
using NeonCat.ThemeSchema;

namespace NeonCat.Cli.Validation;

internal static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            PrintHelp();
            return 0;
        }

        string cmd = args[0].ToLowerInvariant();
        return cmd switch
        {
            "schema-export" => HandleSchemaExport(args),
            "init" => HandleInit(args),
            "validate" => HandleValidate(args),
            "diff" => HandleDiff(args),
            _ => Unknown(cmd)
        };
    }

    private static int HandleSchemaExport(string[] args)
    {
        ThemeSchemaExport export = ThemeSchemaRegistry.ExportSchema();
        string json = JsonSerializer.Serialize(export, ThemeSchemaJsonContext.Default.ThemeSchemaExport);
        if (TryGetArg(args, "--out", out string? outPath) && !string.IsNullOrWhiteSpace(outPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, json, new UTF8Encoding(false));
            Console.WriteLine($"Exported {export.ParameterCount} parameters to {outPath}");
        }
        else
        {
            Console.WriteLine(json);
        }

        return 0;
    }

    private static int HandleInit(string[] args)
    {
        ShaderFamily family = ShaderFamily.LiquidGlass;
        if (TryGetArg(args, "--family", out string? famStr) && Enum.TryParse(famStr, ignoreCase: true, out ShaderFamily parsed))
        {
            family = parsed;
        }

        string id = TryGetArg(args, "--id", out string? idArg) && !string.IsNullOrWhiteSpace(idArg) ? idArg : "custom-theme";
        string name = TryGetArg(args, "--name", out string? nameArg) && !string.IsNullOrWhiteSpace(nameArg) ? nameArg : "NeonCat Custom Theme";
        ThemeDocument doc = ThemeSchemaRegistry.CreateDefaultTemplate(family, id, name);
        string json = JsonSerializer.Serialize(doc, ThemeSchemaJsonContext.Default.ThemeDocument);

        if (TryGetArg(args, "--out", out string? outPath) && !string.IsNullOrWhiteSpace(outPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, json, new UTF8Encoding(false));
            Console.WriteLine($"Initialized {family} theme template at {outPath}");
        }
        else
        {
            Console.WriteLine(json);
        }

        return 0;
    }

    private static int HandleValidate(string[] args)
    {
        if (args.Length < 2 || !File.Exists(args[1]))
        {
            Console.Error.WriteLine("Usage: NeonCat.Cli.Validation validate <theme.json>");
            return 2;
        }

        byte[] bytes = File.ReadAllBytes(args[1]);
        ThemeValidationResult result = ThemeSchemaRegistry.ValidateJson(bytes);
        Console.WriteLine(JsonSerializer.Serialize(result, ThemeSchemaJsonContext.Default.ThemeValidationResult));
        return result.IsValid ? 0 : 1;
    }

    private static int HandleDiff(string[] args)
    {
        if (args.Length < 3 || !File.Exists(args[1]) || !File.Exists(args[2]))
        {
            Console.Error.WriteLine("Usage: NeonCat.Cli.Validation diff <base.json> <target.json>");
            return 2;
        }

        ThemeDocument? a = JsonSerializer.Deserialize(File.ReadAllBytes(args[1]), ThemeSchemaJsonContext.Default.ThemeDocument);
        ThemeDocument? b = JsonSerializer.Deserialize(File.ReadAllBytes(args[2]), ThemeSchemaJsonContext.Default.ThemeDocument);
        if (a is null || b is null)
        {
            Console.Error.WriteLine("Failed to parse one or both theme files.");
            return 2;
        }

        int diffs = 0;
        if (a.Family != b.Family) { Console.WriteLine($"family: {a.Family} -> {b.Family}"); diffs++; }
        if (a.BackdropMode != b.BackdropMode) { Console.WriteLine($"backdropMode: {a.BackdropMode} -> {b.BackdropMode}"); diffs++; }

        foreach (string k in a.Numbers.Keys.Union(b.Numbers.Keys, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            a.Numbers.TryGetValue(k, out double va);
            b.Numbers.TryGetValue(k, out double vb);
            if (Math.Abs(va - vb) > 1e-6) { Console.WriteLine($"numbers.{k}: {va} -> {vb}"); diffs++; }
        }

        foreach (string k in a.Flags.Keys.Union(b.Flags.Keys, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            a.Flags.TryGetValue(k, out bool va);
            b.Flags.TryGetValue(k, out bool vb);
            if (va != vb) { Console.WriteLine($"flags.{k}: {va} -> {vb}"); diffs++; }
        }

        foreach (string k in a.Strings.Keys.Union(b.Strings.Keys, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            a.Strings.TryGetValue(k, out string? va);
            b.Strings.TryGetValue(k, out string? vb);
            if (!string.Equals(va, vb, StringComparison.Ordinal)) { Console.WriteLine($"strings.{k}: {va} -> {vb}"); diffs++; }
        }

        Console.WriteLine($"Total differences: {diffs}");
        return 0;
    }

    private static bool TryGetArg(string[] args, string flag, out string? value)
    {
        for (int i = 1; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                value = args[i + 1];
                return true;
            }
        }

        value = null;
        return false;
    }

    private static int Unknown(string cmd)
    {
        Console.Error.WriteLine($"Unknown command: {cmd}");
        PrintHelp();
        return 2;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("NeonCat.Cli.Validation (MIT OpenSpec, Zero Renderer Dependency)");
        Console.WriteLine("  schema-export [--out <file>]");
        Console.WriteLine("  init [--family LiquidGlass|CyberHud|VaporSynth|NixieBrass|CrtTerminal|FrostedMinimal] [--id <id>] [--name <name>] [--out <file>]");
        Console.WriteLine("  validate <theme.json>");
        Console.WriteLine("  diff <base.json> <target.json>");
    }
}
