using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubLabelService
{
    Task<Result<IReadOnlyList<GitHubLabelInfo>>> ListLabelsAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken);
    Task<Result> EnsureLabelsExistAsync(GitHubRepositoryRef repository, IEnumerable<GitHubLabelInfo> requiredLabels, CancellationToken cancellationToken);
    Task<Result> ApplyLabelsAsync(GitHubRepositoryRef repository, GitHubNodeId issueId, IEnumerable<string> labelNames, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<GitHubLabelInfo>>> DetectUnknownLabelsAsync(GitHubRepositoryRef repository, IEnumerable<string> configuredLabelNames, CancellationToken cancellationToken);
}
