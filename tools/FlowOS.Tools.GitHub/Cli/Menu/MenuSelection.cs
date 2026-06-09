namespace FlowOS.Tools.GitHub.Cli.Menu;

/// <summary>A chosen menu action plus the inputs it needs. Inputs are only set for relevant actions.</summary>
public sealed record MenuSelection(
    MenuAction Action,
    string? Issue = null,
    string? Pr = null,
    string? Env = null,
    bool DryRun = true);
