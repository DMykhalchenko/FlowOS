using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubProjectService
{
    Task<Result<GitHubProjectRef>> ResolveProjectAsync(string owner, string projectTitle, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<GitHubProjectFieldDefinition>>> ListProjectFieldsAsync(GitHubProjectRef project, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<GitHubProjectIssueItemInfo>>> ListIssueProjectItemsAsync(GitHubProjectRef project, CancellationToken cancellationToken);
    Task<Result<string>> AddItemToProjectAsync(GitHubProjectRef project, GitHubNodeId itemNodeId, CancellationToken cancellationToken);
    Task<Result> SetProjectFieldValueAsync(string projectItemId, string fieldName, string value, CancellationToken cancellationToken);
    Task<Result> ValidateProjectAssignmentAsync(GitHubRepositoryRef repository, int issueNumber, string requiredProjectTitle, CancellationToken cancellationToken);

    /// <summary>
    /// Checks whether the token can write to the project.
    /// Returns Success(true) if write capability is confirmed, Success(false) if only read access is available.
    /// Uses read-proxy heuristic — a definitive check requires scope header inspection not available via GraphQL.
    /// </summary>
    Task<Result<bool>> CheckProjectWriteCapabilityAsync(GitHubProjectRef project, CancellationToken cancellationToken);
}
