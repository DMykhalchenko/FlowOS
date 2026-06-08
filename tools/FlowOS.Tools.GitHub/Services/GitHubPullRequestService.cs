using System.Text.Json;
using System.Text;
using System.Linq;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Services;

internal sealed class GitHubPullRequestService : IGitHubPullRequestService
{
    private readonly IGitHubGraphQlClient _graphQlClient;
    private readonly IGitHubProcessGuardService _processGuard;
    private readonly IGitHubRestClient _restClient;

    public GitHubPullRequestService(IGitHubGraphQlClient graphQlClient, IGitHubProcessGuardService processGuard, IGitHubRestClient restClient)
    {
        _graphQlClient = graphQlClient;
        _processGuard = processGuard;
        _restClient = restClient;
    }

    public async Task<Result<GitHubPullRequestDetails>> GetPullRequestAsync(GitHubRepositoryRef repository, int pullRequestNumber, CancellationToken cancellationToken)
    {
        var request = await _graphQlClient.QueryAsync("PullRequestByNumber", GraphQlQueries.PullRequestByNumber, new { owner = repository.Owner, name = repository.Name, number = pullRequestNumber }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return Result<GitHubPullRequestDetails>.Failure(request.Errors);
        }

        if (request.Value!.HasErrors)
        {
            return Result<GitHubPullRequestDetails>.Failure(request.Value.Errors.Select(e => e.Message));
        }

        var prElement = request.Value.Data.GetProperty("repository").GetProperty("pullRequest");
        return Result<GitHubPullRequestDetails>.Success(ParsePullRequest(repository, prElement));
    }

    public async Task<Result<FlowOSPullRequestEvidence>> GeneratePullRequestEvidenceAsync(GitHubPullRequestDetails pullRequestDetails, CancellationToken cancellationToken)
    {
        var validation = await _processGuard.ValidatePullRequestReadinessAsync(pullRequestDetails, cancellationToken).ConfigureAwait(false);
        var builder = new StringBuilder();
        builder.AppendLine("# Pull Request Evidence");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.Summary}");
        builder.AppendLine(!string.IsNullOrWhiteSpace(pullRequestDetails.Body) ? pullRequestDetails.Body.Split('\n').FirstOrDefault() ?? string.Empty : "_No summary available._");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.RelatedIssues}");
        if (pullRequestDetails.ClosingIssues.Any())
        {
            foreach (var issue in pullRequestDetails.ClosingIssues)
                builder.AppendLine($"- #{issue.Number}");
        }
        else
        {
            builder.AppendLine("_No related issues detected._");
        }

        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.Scope}");
        builder.AppendLine(pullRequestDetails.Body.Length > 0 ? "See pull request description for scope details." : "_No scope description available._");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.GitHubMetadata}");
        builder.AppendLine($"- PR: #{pullRequestDetails.Number}");
        builder.AppendLine($"- State: {pullRequestDetails.State}");
        builder.AppendLine($"- Milestone: {pullRequestDetails.Milestone?.Title ?? "None"}");
        builder.AppendLine($"- Labels: {(pullRequestDetails.Labels.Any() ? string.Join(", ", pullRequestDetails.Labels.Select(l => l.Name)) : "None")}");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.AutomationEvidence}");
        builder.AppendLine(pullRequestDetails.ProjectItems.Any() ? "Project assignment and automation evidence is present." : "_No project automation evidence found._");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.Testing}");
        builder.AppendLine("_Describe tests that were run for this change._");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.Traceability}");
        builder.AppendLine(pullRequestDetails.ClosingIssues.Any() ? "Traceable through linked issues." : "_No traceability evidence found._");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.DocumentationUpdates}");
        builder.AppendLine("_Indicate any documentation updates or note that none are required._");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.RiskRollback}");
        builder.AppendLine("_Indicate risk or rollback steps for this PR._");
        builder.AppendLine();
        builder.AppendLine($"## {PullRequestEvidenceCategories.Validation}");
        builder.AppendLine(validation.IsClean ? "All validation checks passed." : validation.ToMarkdownSummary($"PR #{pullRequestDetails.Number}"));

        return Result<FlowOSPullRequestEvidence>.Success(new FlowOSPullRequestEvidence(builder.ToString().TrimEnd(), validation));
    }

    private static GitHubPullRequestDetails ParsePullRequest(GitHubRepositoryRef repository, JsonElement prElement)
    {
        var id = prElement.GetProperty("id").GetString() ?? string.Empty;
        var number = prElement.GetProperty("number").GetInt32();
        var title = prElement.GetProperty("title").GetString() ?? string.Empty;
        var body = prElement.GetProperty("body").GetString() ?? string.Empty;
        var state = prElement.GetProperty("state").GetString() ?? string.Empty;
        var createdAt = prElement.GetProperty("createdAt").GetDateTimeOffset();
        var updatedAt = prElement.GetProperty("updatedAt").GetDateTimeOffset();
        var author = prElement.TryGetProperty("author", out var authorElement) && authorElement.ValueKind == JsonValueKind.Object
            ? authorElement.GetProperty("login").GetString()
            : null;

        var labels = prElement.GetProperty("labels").GetProperty("nodes").EnumerateArray()
            .Select(node => new GitHubLabelInfo(node.GetProperty("name").GetString() ?? string.Empty, node.GetProperty("color").GetString() ?? string.Empty, node.TryGetProperty("description", out var desc) ? desc.GetString() : null))
            .ToArray();

        var milestone = prElement.TryGetProperty("milestone", out var milestoneElement) && milestoneElement.ValueKind == JsonValueKind.Object
            ? new GitHubMilestoneInfo(
                milestoneElement.GetProperty("title").GetString() ?? string.Empty,
                milestoneElement.TryGetProperty("description", out var description) ? description.GetString() : null,
                milestoneElement.TryGetProperty("state", out var milestoneState) ? milestoneState.GetString() ?? string.Empty : string.Empty,
                null)
            : null;

        var projectItems = prElement.GetProperty("projectItems").GetProperty("nodes").EnumerateArray()
            .Select(node =>
            {
                var itemId = node.GetProperty("id").GetString() ?? string.Empty;
                var projectTitle = node.GetProperty("project").GetProperty("title").GetString() ?? string.Empty;
                var fieldValues = node.GetProperty("fieldValues").GetProperty("nodes").EnumerateArray()
                    .Where(fieldNode => fieldNode.TryGetProperty("field", out var fieldEl) && fieldEl.ValueKind == JsonValueKind.Object)
                    .Select(fieldNode =>
                    {
                        var fieldName = fieldNode.GetProperty("field").TryGetProperty("name", out var nameEl)
                            ? nameEl.GetString() ?? string.Empty
                            : string.Empty;
                        var value = fieldNode.TryGetProperty("text", out var textElement)
                            ? textElement.GetString()
                            : fieldNode.TryGetProperty("name", out var nameElement)
                                ? nameElement.GetString()
                                : fieldNode.TryGetProperty("title", out var titleElement)
                                    ? titleElement.GetString()
                                    : fieldNode.TryGetProperty("date", out var dateElement)
                                        ? dateElement.GetString()
                                        : fieldNode.TryGetProperty("number", out var numberElement)
                                            ? numberElement.GetRawText()
                                            : string.Empty;
                        return KeyValuePair.Create(fieldName, value ?? string.Empty);
                    })
                    .Where(kv => !string.IsNullOrEmpty(kv.Key))
                    .GroupBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
                return new GitHubProjectItemInfo(itemId, projectTitle, fieldValues);
            }).ToArray();

        var closingIssues = prElement.TryGetProperty("closingIssuesReferences", out var closingIssuesElement)
            && closingIssuesElement.TryGetProperty("nodes", out var closingIssueNodes)
            ? closingIssueNodes.EnumerateArray()
                .Select(node => new GitHubIssueRef(repository, node.GetProperty("number").GetInt32()))
                .ToArray()
            : Array.Empty<GitHubIssueRef>();

        return new GitHubPullRequestDetails(number, new GitHubNodeId(id), title, body, state, labels, milestone, Array.Empty<GitHubRepositoryRef>(), repository, createdAt, updatedAt, author, projectItems, closingIssues);
    }

    public Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef repository, string title, string head, string @base, string body, CancellationToken cancellationToken)
        => _restClient.CreatePullRequestAsync(repository, title, head, @base, body, cancellationToken);
}
