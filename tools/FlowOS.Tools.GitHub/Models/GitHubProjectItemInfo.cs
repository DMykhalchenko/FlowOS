namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubProjectItemInfo(string ItemId, string ProjectTitle, IReadOnlyDictionary<string, string> FieldValues);
