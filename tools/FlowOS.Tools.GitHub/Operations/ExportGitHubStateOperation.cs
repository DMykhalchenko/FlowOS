using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;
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
        var bodyMirrorRelations = ExtractRelationsFromIssues(issues);
        var nativeRelations = await FetchNativeIssueRelationsAsync(command.Repository, warnings, cancellationToken).ConfigureAwait(false);
        var relations = MergeRelations(bodyMirrorRelations, nativeRelations);
        var projectItems = await FetchProjectItemsAsync(command.Repository, command.ProjectTitle, warnings, cancellationToken).ConfigureAwait(false);
        var pullRequests = await FetchOpenPullRequestsAsync(command.Repository, warnings, cancellationToken).ConfigureAwait(false);

        var snapshot = new FlowOSGitHubStateSnapshot
        {
            ExportedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.Repository.Owner,
            Repository = command.Repository.Name,
            ProjectTitle = command.ProjectTitle,
            Issues = issues.OrderBy(i => i.Number).ToArray(),
            Labels = labels.OrderBy(l => l.Name).ToArray(),
            LabelsComplete = !warnings.Any(w => w.StartsWith("Failed to fetch labels", StringComparison.OrdinalIgnoreCase)),
            Milestones = milestones.OrderBy(m => m.Title).ToArray(),
            ProjectItems = projectItems
                .OrderBy(p => p.ProjectTitle)
                .ThenBy(p => p.ContentType)
                .ThenBy(p => p.IssueNumber == 0 ? int.MaxValue : p.IssueNumber)
                .ThenBy(p => p.PullRequestNumber ?? int.MaxValue)
                .ToArray(),
            Relations = relations.OrderBy(r => r.ParentIssueNumber).ThenBy(r => r.ChildIssueNumber).ToArray(),
            PullRequests = pullRequests.OrderBy(p => p.Number).ToArray(),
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

                var body = node.TryGetProperty("body", out var bodyEl) && bodyEl.ValueKind == JsonValueKind.String
                    ? bodyEl.GetString() ?? string.Empty
                    : string.Empty;

                issues.Add(new FlowOSGitHubIssueSnapshot
                {
                    Number = number,
                    Title = title,
                    State = state,
                    Body = body,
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

    private async Task<List<FlowOSGitHubProjectItemSnapshot>> FetchProjectItemsAsync(
        GitHubRepositoryRef repository, string? projectTitle, List<string> warnings, CancellationToken cancellationToken)
    {
        var projectItems = new List<FlowOSGitHubProjectItemSnapshot>();

        if (string.IsNullOrWhiteSpace(projectTitle))
        {
            warnings.Add("Project item snapshots require a configured project title; skipping Project v2 item export.");
            return projectItems;
        }

        var projectResult = await _graphQlClient.QueryAsync(
            "ProjectV2ByTitle",
            FlowOS.Tools.GitHub.GraphQL.GraphQlQueries.ProjectV2ByTitle,
            new { owner = repository.Owner, projectTitle },
            cancellationToken).ConfigureAwait(false);

        if (projectResult.IsFailure)
        {
            warnings.Add("Failed to resolve project for project item export: " + string.Join("; ", projectResult.Errors));
            return projectItems;
        }

        var projectId = projectResult.Value!.Data.ValueKind != JsonValueKind.Undefined
            ? FindProjectId(projectResult.Value.Data, projectTitle)
            : null;

        if (projectId is null)
        {
            var errorText = projectResult.Value.HasErrors
                ? string.Join("; ", projectResult.Value.Errors.Select(e => e.Message))
                : $"Project '{projectTitle}' not found for owner '{repository.Owner}'.";
            warnings.Add("Failed to resolve project for project item export: " + errorText);
            return projectItems;
        }

        string? cursor = null;
        var hasNextPage = true;

        while (hasNextPage)
        {
            var result = await _graphQlClient.QueryAsync(
                "ProjectItemsWithFieldValues",
                FlowOS.Tools.GitHub.GraphQL.GraphQlQueries.ProjectItemsWithFieldValues,
                new { projectId, after = cursor },
                cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
            {
                warnings.Add("Failed to fetch project item snapshots: " + string.Join("; ", result.Errors));
                break;
            }

            if (result.Value!.HasErrors)
            {
                warnings.Add("GraphQL errors fetching project item snapshots: " + string.Join("; ", result.Value.Errors.Select(e => e.Message)));
                break;
            }

            var node = result.Value.Data.GetProperty("node");
            if (node.ValueKind != JsonValueKind.Object)
            {
                warnings.Add($"Project '{projectTitle}' was not returned while exporting project item snapshots.");
                break;
            }

            var items = node.GetProperty("items");
            var pageInfo = items.GetProperty("pageInfo");

            foreach (var item in items.GetProperty("nodes").EnumerateArray())
            {
                if (!item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var contentType = content.TryGetProperty("__typename", out var typeElement)
                    ? typeElement.GetString() ?? string.Empty
                    : string.Empty;

                int issueNumber = 0;
                int? pullRequestNumber = null;

                if (string.Equals(contentType, "Issue", StringComparison.OrdinalIgnoreCase))
                {
                    issueNumber = content.GetProperty("number").GetInt32();
                }
                else if (string.Equals(contentType, "PullRequest", StringComparison.OrdinalIgnoreCase))
                {
                    pullRequestNumber = content.GetProperty("number").GetInt32();
                }
                else
                {
                    continue;
                }

                projectItems.Add(new FlowOSGitHubProjectItemSnapshot
                {
                    ItemId = item.GetProperty("id").GetString() ?? string.Empty,
                    ContentType = contentType,
                    IssueNumber = issueNumber,
                    PullRequestNumber = pullRequestNumber,
                    ProjectTitle = projectTitle,
                    Fields = ParseProjectFields(item.GetProperty("fieldValues").GetProperty("nodes")),
                });
            }

            hasNextPage = pageInfo.GetProperty("hasNextPage").GetBoolean();
            cursor = hasNextPage ? pageInfo.GetProperty("endCursor").GetString() : null;
        }

        return projectItems;
    }

    private async Task<List<FlowOSGitHubPullRequestSnapshot>> FetchOpenPullRequestsAsync(
        GitHubRepositoryRef repository, List<string> warnings, CancellationToken cancellationToken)
    {
        var pullRequests = new List<FlowOSGitHubPullRequestSnapshot>();
        string? cursor = null;
        var hasNextPage = true;

        while (hasNextPage)
        {
            var variables = new { owner = repository.Owner, name = repository.Name, after = cursor };
            var result = await _graphQlClient.QueryAsync("OpenPullRequests", OpenPullRequestsQuery, variables, cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
            {
                warnings.Add("Failed to fetch pull request snapshots: " + string.Join("; ", result.Errors));
                break;
            }

            if (result.Value!.HasErrors)
            {
                warnings.Add("GraphQL errors fetching pull request snapshots: " + string.Join("; ", result.Value.Errors.Select(e => e.Message)));
                break;
            }

            var pullRequestsNode = result.Value.Data.GetProperty("repository").GetProperty("pullRequests");
            var pageInfo = pullRequestsNode.GetProperty("pageInfo");

            foreach (var node in pullRequestsNode.GetProperty("nodes").EnumerateArray())
            {
                string? milestone = null;
                if (node.TryGetProperty("milestone", out var ms) && ms.ValueKind != JsonValueKind.Null)
                {
                    milestone = ms.GetProperty("title").GetString();
                }

                var labels = node.GetProperty("labels").GetProperty("nodes")
                    .EnumerateArray()
                    .Select(l => l.GetProperty("name").GetString() ?? string.Empty)
                    .OrderBy(n => n)
                    .ToArray();

                var linkedIssues = node.GetProperty("closingIssuesReferences").GetProperty("nodes")
                    .EnumerateArray()
                    .Select(i => i.GetProperty("number").GetInt32())
                    .OrderBy(n => n)
                    .ToArray();

                pullRequests.Add(new FlowOSGitHubPullRequestSnapshot
                {
                    Number = node.GetProperty("number").GetInt32(),
                    NodeId = node.GetProperty("id").GetString(),
                    Title = node.GetProperty("title").GetString() ?? string.Empty,
                    Body = node.TryGetProperty("body", out var bodyEl) && bodyEl.ValueKind == JsonValueKind.String ? bodyEl.GetString() ?? string.Empty : string.Empty,
                    State = node.GetProperty("state").GetString() ?? string.Empty,
                    Labels = labels,
                    Milestone = milestone,
                    HasProjectAssignment = node.TryGetProperty("projectItems", out var pi) &&
                                           pi.ValueKind != JsonValueKind.Null &&
                                           pi.GetProperty("nodes").GetArrayLength() > 0,
                    LinkedIssueNumbers = linkedIssues,
                });
            }

            hasNextPage = pageInfo.GetProperty("hasNextPage").GetBoolean();
            cursor = hasNextPage ? pageInfo.GetProperty("endCursor").GetString() : null;
        }

        return pullRequests;
    }

    private async Task<List<FlowOSGitHubRelationSnapshot>> FetchNativeIssueRelationsAsync(
        GitHubRepositoryRef repository, List<string> warnings, CancellationToken cancellationToken)
    {
        var relations = new List<FlowOSGitHubRelationSnapshot>();
        string? cursor = null;
        var hasNextPage = true;

        while (hasNextPage)
        {
            var variables = new { owner = repository.Owner, name = repository.Name, after = cursor };
            var result = await _graphQlClient.QueryAsync("OpenIssueRelations", OpenIssueRelationsQuery, variables, cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
            {
                warnings.Add("Failed to fetch native sub-issue relation snapshots: " + string.Join("; ", result.Errors));
                break;
            }

            if (result.Value!.HasErrors)
            {
                warnings.Add("GraphQL errors fetching native sub-issue relation snapshots: " + string.Join("; ", result.Value.Errors.Select(e => e.Message)));
                break;
            }

            var issuesNode = result.Value.Data.GetProperty("repository").GetProperty("issues");
            var pageInfo = issuesNode.GetProperty("pageInfo");

            foreach (var node in issuesNode.GetProperty("nodes").EnumerateArray())
            {
                var issueNumber = node.GetProperty("number").GetInt32();

                if (node.TryGetProperty("parent", out var parent) && parent.ValueKind == JsonValueKind.Object)
                {
                    relations.Add(new FlowOSGitHubRelationSnapshot
                    {
                        ParentIssueNumber = parent.GetProperty("number").GetInt32(),
                        ChildIssueNumber = issueNumber,
                        RelationType = "parent",
                        Source = "Native",
                    });
                }

                if (node.TryGetProperty("subIssues", out var subIssues) && subIssues.ValueKind == JsonValueKind.Object)
                {
                    foreach (var child in subIssues.GetProperty("nodes").EnumerateArray())
                    {
                        relations.Add(new FlowOSGitHubRelationSnapshot
                        {
                            ParentIssueNumber = issueNumber,
                            ChildIssueNumber = child.GetProperty("number").GetInt32(),
                            RelationType = "parent",
                            Source = "Native",
                        });
                    }
                }
            }

            hasNextPage = pageInfo.GetProperty("hasNextPage").GetBoolean();
            cursor = hasNextPage ? pageInfo.GetProperty("endCursor").GetString() : null;
        }

        return relations;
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
        var relations = new List<FlowOSGitHubRelationSnapshot>();

        foreach (var issue in issues)
        {
            if (string.IsNullOrWhiteSpace(issue.Body))
            {
                continue;
            }

            var parsed = RelationBodyMirrorParser.Parse(issue.Body, string.Empty, string.Empty);
            foreach (var (parentNumber, _, _) in parsed)
            {
                relations.Add(new FlowOSGitHubRelationSnapshot
                {
                    ParentIssueNumber = parentNumber,
                    ChildIssueNumber = issue.Number,
                    RelationType = "parent",
                    Source = "BodyMirror",
                });
            }
        }

        return relations;
    }

    private static IReadOnlyList<FlowOSGitHubProjectFieldSnapshot> ParseProjectFields(JsonElement fieldNodes)
    {
        var fields = new List<FlowOSGitHubProjectFieldSnapshot>();

        foreach (var fieldNode in fieldNodes.EnumerateArray())
        {
            if (!fieldNode.TryGetProperty("field", out var field) || field.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var fieldName = field.GetProperty("name").GetString() ?? string.Empty;
            string? value = null;

            if (fieldNode.TryGetProperty("text", out var textElement))
            {
                value = textElement.GetString();
            }
            else if (fieldNode.TryGetProperty("name", out var nameElement))
            {
                value = nameElement.GetString();
            }
            else if (fieldNode.TryGetProperty("title", out var titleElement))
            {
                value = titleElement.GetString();
            }
            else if (fieldNode.TryGetProperty("date", out var dateElement))
            {
                value = dateElement.GetString();
            }
            else if (fieldNode.TryGetProperty("number", out var numberElement))
            {
                value = numberElement.GetRawText();
            }

            if (!string.IsNullOrWhiteSpace(fieldName))
            {
                fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = fieldName, Value = value });
            }
        }

        return fields.OrderBy(f => f.Name).ToArray();
    }

    private static List<FlowOSGitHubRelationSnapshot> MergeRelations(params IEnumerable<FlowOSGitHubRelationSnapshot>[] relationSets)
    {
        return relationSets
            .SelectMany(r => r)
            .GroupBy(
                r => (r.ParentIssueNumber, r.ChildIssueNumber, r.RelationType, r.Source),
                r => r)
            .Select(g => g.First())
            .ToList();
    }

    private static string? FindProjectId(JsonElement data, string projectTitle)
    {
        foreach (var scope in new[] { "user", "organization" })
        {
            if (!data.TryGetProperty(scope, out var scopeElement) || scopeElement.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (!scopeElement.TryGetProperty("projectsV2", out var projectsElement))
            {
                continue;
            }

            foreach (var node in projectsElement.GetProperty("nodes").EnumerateArray())
            {
                if (string.Equals(node.GetProperty("title").GetString(), projectTitle, StringComparison.OrdinalIgnoreCase))
                {
                    return node.GetProperty("id").GetString();
                }
            }
        }

        return null;
    }

    private const string OpenIssuesQuery = @"query OpenIssues($owner: String!, $name: String!, $after: String) {
  repository(owner: $owner, name: $name) {
    issues(first: 100, after: $after, states: [OPEN]) {
      pageInfo { hasNextPage endCursor }
      nodes {
        id
        number
        title
        body
        state
        milestone { title }
        labels(first: 20) { nodes { name } }
        projectItems(first: 5) { nodes { id } }
      }
    }
  }
}";

    private const string OpenIssueRelationsQuery = @"query OpenIssueRelations($owner: String!, $name: String!, $after: String) {
  repository(owner: $owner, name: $name) {
    issues(first: 100, after: $after, states: [OPEN]) {
      pageInfo { hasNextPage endCursor }
      nodes {
        number
        parent { number }
        subIssues(first: 100) { nodes { number } }
      }
    }
  }
}";

    private const string OpenPullRequestsQuery = @"query OpenPullRequests($owner: String!, $name: String!, $after: String) {
  repository(owner: $owner, name: $name) {
    pullRequests(first: 100, after: $after, states: [OPEN]) {
      pageInfo { hasNextPage endCursor }
      nodes {
        id
        number
        title
        body
        state
        milestone { title }
        labels(first: 20) { nodes { name } }
        projectItems(first: 5) { nodes { id } }
        closingIssuesReferences(first: 20) { nodes { number title } }
      }
    }
  }
}";
}
