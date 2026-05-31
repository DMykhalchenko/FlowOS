using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Services;

internal sealed class GitHubMilestoneService : IGitHubMilestoneService
{
    private readonly IGitHubGraphQlClient _graphQlClient;

    public GitHubMilestoneService(IGitHubGraphQlClient graphQlClient)
    {
        _graphQlClient = graphQlClient;
    }

    public async Task<Result<IReadOnlyList<GitHubMilestoneInfo>>> ListMilestonesAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var response = await _graphQlClient.QueryAsync("Milestones", GraphQlQueries.Milestones, new { owner = repository.Owner, name = repository.Name, first = 100 }, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return Result<IReadOnlyList<GitHubMilestoneInfo>>.Failure(response.Errors);
        }

        if (response.Value!.HasErrors)
        {
            return Result<IReadOnlyList<GitHubMilestoneInfo>>.Failure(response.Value.Errors.Select(e => e.Message));
        }

        var milestoneNodes = response.Value.Data.GetProperty("repository").GetProperty("milestones").GetProperty("nodes").EnumerateArray();
        var milestones = milestoneNodes.Select(node => new GitHubMilestoneInfo(
                node.GetProperty("title").GetString() ?? string.Empty,
                node.TryGetProperty("description", out var description) ? description.GetString() : null,
                node.GetProperty("state").GetString() ?? string.Empty,
                node.TryGetProperty("dueOn", out var dueOn) && dueOn.ValueKind == System.Text.Json.JsonValueKind.String ? dueOn.GetDateTimeOffset() : null,
                node.GetProperty("id").GetString()))
            .ToArray();

        return Result<IReadOnlyList<GitHubMilestoneInfo>>.Success(milestones);
    }

    public async Task<Result<GitHubMilestoneInfo>> ResolveMilestoneAsync(GitHubRepositoryRef repository, string milestoneTitle, CancellationToken cancellationToken)
    {
        var response = await _graphQlClient.QueryAsync("Milestones", GraphQlQueries.Milestones, new { owner = repository.Owner, name = repository.Name, first = 100 }, cancellationToken).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return Result<GitHubMilestoneInfo>.Failure(response.Errors);
        }

        if (response.Value!.HasErrors)
        {
            return Result<GitHubMilestoneInfo>.Failure(response.Value.Errors.Select(e => e.Message));
        }

        var milestoneNodes = response.Value.Data.GetProperty("repository").GetProperty("milestones").GetProperty("nodes").EnumerateArray();
        var matched = milestoneNodes.Select(node => new GitHubMilestoneInfo(
                node.GetProperty("title").GetString() ?? string.Empty,
                node.TryGetProperty("description", out var description) ? description.GetString() : null,
                node.GetProperty("state").GetString() ?? string.Empty,
                node.TryGetProperty("dueOn", out var dueOn) && dueOn.ValueKind == System.Text.Json.JsonValueKind.String ? dueOn.GetDateTimeOffset() : null,
                node.GetProperty("id").GetString()))
            .FirstOrDefault(m => string.Equals(m.Title, milestoneTitle, StringComparison.OrdinalIgnoreCase));

        if (matched is null)
        {
            return Result<GitHubMilestoneInfo>.Failure($"Milestone '{milestoneTitle}' not found in repository '{repository.FullName}'.");
        }

        return Result<GitHubMilestoneInfo>.Success(matched);
    }

    public Task<FlowOSProcessResult> ValidateMilestoneAsync(string? milestoneTitle)
    {
        if (string.IsNullOrWhiteSpace(milestoneTitle))
        {
            return Task.FromResult(FlowOSProcessResult.Failure(new[] { new FlowOSProcessViolation("MissingMilestone", "Issue is missing a milestone or justification.") }, null, new[] { "Add a FlowOS milestone or supply explicit no-milestone justification." }, true));
        }

        if (!FlowOSMilestone.KnownMilestones.Contains(milestoneTitle, StringComparer.OrdinalIgnoreCase))
        {
            return Task.FromResult(FlowOSProcessResult.Failure(new[] { new FlowOSProcessViolation("UnknownMilestone", $"Milestone '{milestoneTitle}' is not part of the FlowOS milestone taxonomy.") }, null, new[] { "Use one of the known FlowOS milestone names." }, true));
        }

        return Task.FromResult(FlowOSProcessResult.Success());
    }

#pragma warning disable CS0618 // implementing obsolete interface member intentionally
    public Task<Result> AssignMilestoneAsync(GitHubNodeId issueId, string milestoneTitle, CancellationToken cancellationToken)
    {
        return Task.FromResult(Result.Failure(
            "AssignMilestoneAsync requires a repository context. Use IGitHubIssueService.SetMilestoneAsync with an explicit repository."));
    }
#pragma warning restore CS0618
}
