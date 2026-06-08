using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record CreateIssueCommand(
    GitHubRepositoryRef Repository,
    string Title,
    string Body,
    IReadOnlyList<string> Labels,
    string? Milestone,
    bool Confirm);

public sealed record CreateIssueReport(int IssueNumber, string Url);

/// <summary>
/// Creates a GitHub issue through the single audited writer. Creation is a consequential
/// mutation (RequiresConfirm): it validates required metadata first and refuses to act
/// without explicit confirmation.
/// </summary>
public sealed class CreateIssueOperation
{
    private readonly IGitHubIssueService _issueService;

    public CreateIssueOperation(IGitHubIssueService issueService)
        => _issueService = issueService;

    public async Task<Result<CreateIssueReport>> ExecuteAsync(CreateIssueCommand command, CancellationToken cancellationToken)
    {
        var validationErrors = IssueCreateValidator.Validate(command.Title, command.Labels, command.Milestone);
        if (validationErrors.Count > 0)
            return Result<CreateIssueReport>.Failure(validationErrors);

        if (!command.Confirm)
            return Result<CreateIssueReport>.Failure("Creating an issue is consequential; pass --confirm to proceed (or --dry-run to preview).");

        var created = await _issueService.CreateIssueAsync(
            command.Repository, command.Title, command.Body, command.Labels, command.Milestone, cancellationToken).ConfigureAwait(false);
        if (created.IsFailure)
            return Result<CreateIssueReport>.Failure(created.Errors);

        var issue = created.Value!;
        var url = $"https://github.com/{command.Repository.Owner}/{command.Repository.Name}/issues/{issue.Number}";
        return Result<CreateIssueReport>.Success(new CreateIssueReport(issue.Number, url));
    }
}
