namespace FlowOS.Tools.GitHub.Models;

public sealed record MergedBranchInfo(
    string BranchName,
    int PrNumber,
    string PrTitle,
    DateTimeOffset MergedAt);
