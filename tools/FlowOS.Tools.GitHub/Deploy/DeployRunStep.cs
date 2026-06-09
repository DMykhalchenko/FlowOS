namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>One ordered step of a deploy run: a human label and the command to run it.</summary>
public sealed record DeployRunStep(string Name, string Description, IReadOnlyList<string> Command)
{
    public string ToCommandLine() => string.Join(' ', Command.Select(Quote));

    private static string Quote(string arg)
        => arg.Length == 0 || arg.Contains(' ', StringComparison.Ordinal) ? $"\"{arg}\"" : arg;
}
