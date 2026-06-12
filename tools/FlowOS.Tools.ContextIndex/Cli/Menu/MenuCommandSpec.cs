namespace FlowOS.Tools.ContextIndex.Cli.Menu;

/// <summary>A declarative menu entry: which command, in which group, and the inputs it prompts for.</summary>
public sealed record MenuCommandSpec(
    string Group,
    string Label,
    IReadOnlyList<string> Args,
    IReadOnlyList<MenuInput> Inputs);
