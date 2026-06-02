namespace FlowOS.Tools.GitHub.LocalRules.Models;

public sealed record FlowOSPullRequestTemplateDefinition
{
    public string FilePath { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public IReadOnlyList<string> Sections { get; init; } = Array.Empty<string>();

    /// <summary>Sections whose following content does not contain an "Optional" marker.</summary>
    public IReadOnlyList<string> RequiredSections { get; init; } = Array.Empty<string>();
}
