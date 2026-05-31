using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Abstraction;

public enum GitHubRelationMode
{
    NativePreferred,
    NativeOnly,
    BodyMirrorOnly,
    AuditOnly
}

public sealed record RelationPatchResult(bool IsSuccess, string UpdatedBody, string? PatchDescription, IReadOnlyList<string> Violations, bool RequiresManualVerification)
{
    public static RelationPatchResult NoChange() => new(true, string.Empty, null, Array.Empty<string>(), false);
}

public interface IGitHubRelationService
{
    Task<Result<RelationPatchResult>> EnsureParentRelationAsync(GitHubRepositoryRef repository, int parentIssueNumber, int childIssueNumber, GitHubRelationMode mode, bool dryRun, CancellationToken cancellationToken);
    Task<Result<FlowOSRelationAuditReport>> AuditRelationsAsync(IReadOnlyDictionary<int, int> backlogMap, GitHubRepositoryRef defaultRepository, GitHubRelationMode mode, CancellationToken cancellationToken);
}
