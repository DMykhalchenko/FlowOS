namespace FlowOS.Tools.ContextIndex.Cli.Menu;

public enum MenuInputKind
{
    Number,
    Text,
    Path,
    Choice,
    Flag,
}

/// <summary>One prompt for a command argument: the flag it fills and how to collect it.</summary>
public sealed record MenuInput(
    string Flag,
    string Prompt,
    MenuInputKind Kind,
    IReadOnlyList<string>? Choices = null,
    string? Default = null,
    bool DefaultOn = true);
