using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Cli.Commands;

internal static class DiagramModulesCommand
{
    public static int Execute(string[] args)
    {
        var root = CommandHelper.GetOption(args, "--root") ?? "src/Modules";
        var outPath = CommandHelper.GetOption(args, "--out");
        var title = CommandHelper.GetOption(args, "--title") ?? "FlowOS module dependencies";

        var result = new BuildModuleGraphOperation().Execute(new BuildModuleGraphCommand(root, title));
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Module graph generation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var mermaid = result.Value!;

        if (outPath is null)
        {
            Console.WriteLine(mermaid);
            return 0;
        }

        // Wrap in a fenced ```mermaid block so the .md renders on GitHub.
        var markdown = $"# {title} — module graph\n\n```mermaid\n{mermaid}```\n";
        var normalized = outPath.Replace('/', Path.DirectorySeparatorChar);
        Directory.CreateDirectory(Path.GetDirectoryName(normalized) ?? ".");
        File.WriteAllText(normalized, markdown);
        Console.WriteLine($"Module graph written to: {outPath}");
        return 0;
    }
}
