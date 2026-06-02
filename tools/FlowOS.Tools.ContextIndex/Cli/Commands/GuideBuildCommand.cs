using System.Text.Json;
using FlowOS.Tools.ContextIndex.Models;
using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Cli.Commands;

internal static class GuideBuildCommand
{
    public static int Execute(string[] args)
    {
        var indexPath = CommandHelper.GetOption(args, "--index")
            ?? ".tmp/flowos/context-index/flowos-context-index.json";
        var outPath = CommandHelper.GetOption(args, "--out")
            ?? ".tmp/flowos/context-index/flowos-context-guide.md";

        var normalizedIndex = indexPath.Replace('/', Path.DirectorySeparatorChar);
        if (!File.Exists(normalizedIndex))
        {
            Console.Error.WriteLine($"Index file not found: {indexPath}. Run 'flowos-context index build' first.");
            return 1;
        }

        FlowOSContextIndex index;
        try
        {
            var json = File.ReadAllText(normalizedIndex);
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

        var operation = new BuildContextGuideOperation();
        var result = operation.Execute(new BuildContextGuideCommand(index));

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Guide build failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var normalizedOut = outPath.Replace('/', Path.DirectorySeparatorChar);
        Directory.CreateDirectory(Path.GetDirectoryName(normalizedOut) ?? ".");
        File.WriteAllText(normalizedOut, result.Value!);

        Console.WriteLine($"Context guide written to: {outPath}");

        return 0;
    }
}
