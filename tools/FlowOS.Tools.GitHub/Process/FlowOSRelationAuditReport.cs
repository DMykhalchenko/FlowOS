using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Process;

public sealed record FlowOSRelationAuditReport(
    GitHubRepositoryRef? CheckedRepository,
    IReadOnlyList<GitHubIssueRelationInfo> Relations,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> IssuesRequiringManualReview);
