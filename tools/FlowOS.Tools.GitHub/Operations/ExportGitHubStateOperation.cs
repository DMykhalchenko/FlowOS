using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ExportGitHubStateCommand(
    GitHubRepositoryRef Repository,
    string? ProjectTitle,
    string OutputPath);

public sealed class ExportGitHubStateOperation
{
    private readonly IGitHubGraphQlClient _graphQlClient;
    private readonly IGitHubLabelService _labelService;
    private readonly IGitHubMilestoneService _milestoneService;

    public ExportGitHubStateOperation(
        IGitHubGraphQlClient graphQlClient,
        IGitHubLabelService labelService,
        IGitHubMilestoneService milestoneService)
    {
        _graphQlClient = graphQlClient;
        _labelService = labelService;
        _milestoneService = milestoneService;
    }

    public async Task<Result<FlowOSGitHubStateSnapshot>> ExecuteAsync(ExportGitHubStateCommand command, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();

        var issues = await FetchOpenIssuesAsync(command.Repository, warnings, cancellationToken).ConfigureAwait(false);
        var labels = await FetchLabelsAsync(command.Repository, warnings, cancellationToken).ConfigureAwait(false);
        var milestones = await FetchMilestonesAsync(command.Repository, warnings, cancellationToken).ConfigureAwait(false);
        var relations = ExtractRelationsFromIssues(issues);

        warnings.Add("Project item snapshots are not exported in state snapshots. Project assignments are captured only via issue-level HasProjectAssignment.");
        warnings.Add("Pull request snapshots are not exported in state snapshots.");
        warnings.Add("Relation snapshots are not exported in state snapshots. Relation drift uses backlog map and issue body parsing instead.");

        var snapshot = new FlowOSGitHubStateSnapshot
        {
            ExportedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.Repository.Owner,
            Repository = command.Repository.Name,
            ProjectTitle = command.ProjectTitle,
            Issues = issues.OrderBy(i => i.Number).ToArray(),
            Labels = labels.OrderBy(l => l.Name).ToArray(),
            Milestones = milestones.OrderBy(m => m.Title).ToArray(),
            Relations = relations.OrderBy(r => r.ParentIssueNumber).ThenBy(r => r.ChildIssueNumber).ToArray(),
            Warnings = warnings,
        };

        return Result<FlowOSGitHubStateSnapshot>.Success(snapshot);
    }

    private async Task<List<FlowOSGitHubIssueSnapshot>> FetchOpenIssuesAsync(
        GitHubRepositoryRef repository, List<string> warnings, CancellationToken cancellationToken)
    {
        var issues = new List<FlowOSGitHubIssueSnapshot>();
        string? cursor = null;
        var hasNextPage = true;

        while (hasNextPage)
        {
            var variables = new { owner = repository.Owner, name = repository.Name, after = cursor };
            var result = await _graphQlClient.QueryAsync("OpenIssues", OpenIssuesQuery, variables, cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
            {
                warnings.Add("Failed to fetch issues: " + string.Join("; ", result.Errors));
                break;
            }

            if (result.Value!.HasErrors)
            {
                warnings.Add("GraphQL errors fetching issues: " + string.Join("; ", result.Value.Errors.Select(e => e.Message)));
                break;
            }

            var repo = result.Value.Data.GetProperty("repository");
            var issuesNode = repo.GetProperty("issues");
            var pageInfo = issuesNode.GetProperty("pageInfo");

            foreach (var node in issuesNode.GetProperty("nodes").EnumerateArray())
            {
                var number = node.GetProperty("number").GetInt32();
                var title = node.GetProperty("title").GetString() ?? string.Empty;
                var state = node.GetProperty("state").GetString() ?? string.Empty;
                var nodeId = node.GetProperty("id").GetString();

                string? milestone = null;
                if (node.TryGetProperty("milestone", out var ms) && ms.ValueKind != JsonValueKind.Null)
                {
                    milestone = ms.GetProperty("title").GetString();
                }

                var labelNames = node.GetProperty("labels").GetProperty("nodes")
                    .EnumerateArray()
                    .Select(l => l.GetProperty("name").GetString() ?? string.Empty)
                    .OrderBy(n => n)
                    .ToArray();

                var hasProject = node.TryGetProperty("projectItems", out var pi) &&
                                 pi.ValueKind != JsonValueKind.Null &&
                                 pi.GetProperty("nodes").GetArrayLength() > 0;

                issues.Add(new FlowOSGitHubIssueSnapshot
                {
                    Number = number,
                    Title = title,
                    State = state,
                    Labels = labelNames,
                    Milestone = milestone,
                    HasProjectAssignment = hasProject,
                    NodeId = nodeId,
                });
            }

            hasNextPage = pageInfo.GetProperty("hasNextPage").GetBoolean();
            cursor = hasNextPage ? pageInfo.GetProperty("endCursor").GetString() : null;
        }

        return issues;
    }

    private async Task<List<FlowOSGitHubLabelSnapshot>> FetchLabelsAsync(
        GitHubRepositoryRef repository, List<string> warnings, CancellationToken cancellationToken)
    {
        var result = await _labelService.ListLabelsAsync(repository, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            warnings.Add("Failed to fetch labels: " + string.Join("; ", result.Errors));
            return new List<FlowOSGitHubLabelSnapshot>();
        }

        return result.Value!.Select(l => new FlowOSGitHubLabelSnapshot
        {
            Name = l.Name,
            Color = l.Color,
            Description = l.Description,
        }).ToList();
    }

    private async Task<List<FlowOSGitHubMilestoneSnapshot>> FetchMilestonesAsync(
        GitHubRepositoryRef repository, List<string> warnings, CancellationToken cancellationToken)
    {
        var result = await _milestoneService.ListMilestonesAsync(repository, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            warnings.Add("Failed to fetch milestones: " + string.Join("; ", result.Errors));
            return new List<FlowOSGitHubMilestoneSnapshot>();
        }

        return result.Value!.Select(m => new FlowOSGitHubMilestoneSnapshot
        {
            Title = m.Title,
            State = m.State ?? "open",
        }).ToList();
    }

    private static List<FlowOSGitHubRelationSnapshot> ExtractRelationsFromIssues(List<FlowOSGitHubIssueSnapshot> issues)
    {
        // Relations are extracted separately via body mirror parsing in a real scenario.
        // Here we return an empty list; body mirror parsing is handled by the relation service.
        return new List<FlowOSGitHubRelationSnapshot>();
    }

    private const string OpenIssuesQuery = @"query OpenIssues($owner: String!, $name: String!, $after: String) {
  repository(owner: $owner, name: $name) {
    issues(first: 100, after: $after, states: [OPEN]) {
      pageInfo { hasNextPage endCursor }
      nodes {
        id
        number
        title
        state
        milestone { title }
        labels(first: 20) { nodes { name } }
        projectItems(first: 5) { nodes { id } }
      }
    }
  }
}";
}
