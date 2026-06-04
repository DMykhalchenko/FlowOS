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
}
