using System.Text.Json;
using FlowOS.Tools.ContextIndex.Models;
using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Cli.Commands;

internal static class IndexValidateCommand
{
    public static int Execute(string[] args)
    {
        var indexPath = CommandHelper.GetOption(args, "--index")
            ?? ".tmp/flowos/context-index/flowos-context-index.json";
        var root = CommandHelper.GetOption(args, "--root") ?? Directory.GetCurrentDirectory();
        var maxAgeDays = int.TryParse(CommandHelper.GetOption(args, "--max-age-days"), out var d) ? d : 7;

        var normalizedPath = indexPath.Replace('/', Path.DirectorySeparatorChar);
        if (!File.Exists(normalizedPath))
        {
            Console.Error.WriteLine($"Index file not found: {indexPath}. Run 'flowos-context index build' first.");
            return 1;
        }

        FlowOSContextIndex index;
        try
        {
            var json = File.ReadAllText(normalizedPath);
            index = JsonSerializer.Deserialize<FlowOSContextIndex>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            }) ?? throw new InvalidOperationException("Deserialized index is null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read index: {ex.Message}");
            return 1;
        }

        var command = new ValidateContextIndexCommand(index, root, TimeSpan.FromDays(maxAgeDays));
        var operation = new ValidateContextIndexOperation();
        var result = operation.Execute(command);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Validation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var validation = result.Value!;

        foreach (var violation in validation.SchemaViolations)
            Console.Error.WriteLine($"[SCHEMA] {violation}");

        foreach (var missing in validation.MissingPaths)
            Console.Error.WriteLine($"[MISSING] {missing}");

        foreach (var stale in validation.StaleEntries)
            Console.WriteLine($"[STALE] {stale}");

        if (validation.IsValid)
        {
            Console.WriteLine($"Index is valid. Entries: {index.Entries.Length}. Stale: {validation.StaleEntries.Count}.");
            return 0;
        }

        Console.Error.WriteLine($"Index has {validation.MissingPaths.Count} missing path(s) and {validation.SchemaViolations.Count} schema violation(s).");
        return 2;
    }
}
