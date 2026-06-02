using System.Text.Json;
using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Cli.Commands;

internal static class IndexBuildCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static int Execute(string[] args)
    {
        var root = CommandHelper.GetOption(args, "--root") ?? DetectRepositoryRoot();
        var outPath = CommandHelper.GetOption(args, "--out") ?? ".tmp/flowos/context-index/flowos-context-index.json";
        var include = CommandHelper.GetMultiOption(args, "--include");
        var exclude = CommandHelper.GetMultiOption(args, "--exclude");

        if (root is null)
        {
            Console.Error.WriteLine("Cannot detect repository root. Provide --root <path>.");
            return 1;
        }

        var command = new BuildContextIndexCommand(root, include, exclude);
        var operation = new BuildContextIndexOperation();
        var result = operation.Execute(command);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Index build failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var index = result.Value!;

        foreach (var warning in index.Warnings)
            Console.WriteLine($"[WARN] {warning}");

        var normalizedOut = outPath.Replace('/', Path.DirectorySeparatorChar);
        Directory.CreateDirectory(Path.GetDirectoryName(normalizedOut) ?? ".");
        File.WriteAllText(normalizedOut, JsonSerializer.Serialize(index, JsonOptions));

        Console.WriteLine($"Context index written to: {outPath}");
        Console.WriteLine($"  Entries: {index.Entries.Length}");
        Console.WriteLine($"  Warnings: {index.Warnings.Count}");

        return 0;
    }

    private static string? DetectRepositoryRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")))
                return dir.FullName;
            dir = dir.Parent;
        }

        return null;
    }
}
