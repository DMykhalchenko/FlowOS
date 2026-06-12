using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Cli.Commands;

internal static class DiagramCommand
{
    public static int Execute(string[] args)
    {
        var module = CommandHelper.GetOption(args, "--module");
        var path = CommandHelper.GetOption(args, "--path")
            ?? (module is null ? null : $"src/Modules/{module}/FlowOS.Modules.{module}.Domain");
        var outPath = CommandHelper.GetOption(args, "--out");
        var title = CommandHelper.GetOption(args, "--title") ?? module ?? Path.GetFileName(path?.TrimEnd('/', '\\') ?? "diagram");

        if (path is null)
        {
            Console.Error.WriteLine("Provide --path <dir> or --module <Name>.");
            return 1;
        }

        var result = new BuildClassDiagramOperation().Execute(new BuildClassDiagramCommand(path, title));
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Diagram generation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var mermaid = result.Value!;

        if (outPath is null)
        {
            Console.WriteLine(mermaid);
            return 0;
        }

        // Wrap in a fenced ```mermaid block so the .md renders on GitHub.
        var markdown = $"# {title} — class diagram\n\n```mermaid\n{mermaid}```\n";
        var normalized = outPath.Replace('/', Path.DirectorySeparatorChar);
        Directory.CreateDirectory(Path.GetDirectoryName(normalized) ?? ".");
        File.WriteAllText(normalized, markdown);
        Console.WriteLine($"Class diagram written to: {outPath}");
        return 0;
    }
}
