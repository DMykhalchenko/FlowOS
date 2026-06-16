using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Services;

internal sealed class GitHubIssueService : IGitHubIssueService
{
    private readonly IGitHubGraphQlClient _graphQlClient;
    private readonly IGitHubRestClient _restClient;
    private readonly IGitHubNodeIdResolver _nodeIdResolver;
    private readonly IGitHubMilestoneService _milestoneService;
    private readonly IGitHubProjectService _projectService;
    private readonly IGitHubLabelService _labelService;

    public GitHubIssueService(
        IGitHubGraphQlClient graphQlClient,
        IGitHubRestClient restClient,
        IGitHubNodeIdResolver nodeIdResolver,
        IGitHubMilestoneService milestoneService,
        IGitHubProjectService projectService,
        IGitHubLabelService labelService)
    {
        _graphQlClient = graphQlClient;
        _restClient = restClient;
        _nodeIdResolver = nodeIdResolver;
        _milestoneService = milestoneService;
        _projectService = projectService;
        _labelService = labelService;
    }

    public async Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
    {
        var request = await _graphQlClient.QueryAsync("IssueByNumber", GraphQlQueries.IssueByNumber, new { owner = repository.Owner, name = repository.Name, number = issueNumber }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return Result<GitHubIssueDetails>.Failure(request.Errors);
        }

        if (request.Value!.HasErrors)
        {
            return Result<GitHubIssueDetails>.Failure(request.Value.Errors.Select(e => e.Message));
        }

        var issueElement = request.Value.Data.GetProperty("repository").GetProperty("issue");
        return ParseIssueDetails(repository, issueElement);
    }

    public async Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef repository, string title, string body, IEnumerable<string>? labels, string? milestoneTitle, CancellationToken cancellationToken)
    {
        var repositoryIdResult = await _nodeIdResolver.ResolveRepositoryNodeIdAsync(repository, cancellationToken).ConfigureAwait(false);
        if (repositoryIdResult.IsFailure)
        {
            return Result<GitHubIssueDetails>.Failure(repositoryIdResult.Errors);
        }

        string? milestoneId = null;
        if (!string.IsNullOrWhiteSpace(milestoneTitle))
        {
            var milestoneResult = await _milestoneService.ResolveMilestoneAsync(repository, milestoneTitle, cancellationToken).ConfigureAwait(false);
            if (milestoneResult.IsFailure)
            {
                return Result<GitHubIssueDetails>.Failure(milestoneResult.Errors);
            }
            milestoneId = milestoneResult.Value?.Id;
        }

        var variables = new
        {
            repositoryId = repositoryIdResult.Value!.Value,
            title,
            body,
            labelIds = Array.Empty<string>(),
            milestoneId
        };

        var mutation = await _graphQlClient.MutateAsync("CreateIssue", GraphQlMutations.CreateIssue, variables, cancellationToken).ConfigureAwait(false);
        if (mutation.IsFailure)
        {
            return Result<GitHubIssueDetails>.Failure(mutation.Errors);
        }

        if (mutation.Value!.HasErrors)
        {
            return Result<GitHubIssueDetails>.Failure(mutation.Value.Errors.Select(e => e.Message));
        }

        var issue = mutation.Value.Data.GetProperty("createIssue").GetProperty("issue");
        var issueNumber = issue.GetProperty("number").GetInt32();

        var createdResult = await GetIssueAsync(repository, issueNumber, cancellationToken).ConfigureAwait(false);
        if (createdResult.IsFailure)
        {
            return createdResult;
        }

        if (labels is not null)
        {
            var applyResult = await _labelService.ApplyLabelsAsync(repository, createdResult.Value!.NodeId, labels, cancellationToken).ConfigureAwait(false);
            if (applyResult.IsFailure)
            {
                return Result<GitHubIssueDetails>.Failure(applyResult.Errors);
            }
            // refresh after labels applied
            createdResult = await GetIssueAsync(repository, issueNumber, cancellationToken).ConfigureAwait(false);
        }

        return createdResult;
    }

    public async Task<Result> UpdateIssueBodyAsync(GitHubNodeId issueId, string body, bool dryRun, CancellationToken cancellationToken)
    {
        if (dryRun)
        {
            return Result.Success();
        }

        var mutation = await _graphQlClient.MutateAsync("UpdateIssueBody", GraphQlMutations.UpdateIssueBody, new { issueId = issueId.Value, body }, cancellationToken).ConfigureAwait(false);
        if (mutation.IsFailure)
        {
            return mutation;
        }

        if (mutation.Value!.HasErrors)
        {
            return Result.Failure(mutation.Value.Errors.Select(e => e.Message));
        }

        return Result.Success();
    }

    public async Task<Result> AddSubIssueAsync(GitHubNodeId parentIssueId, GitHubNodeId childIssueId, bool dryRun, CancellationToken cancellationToken)
    {
        if (dryRun)
        {
            return Result.Success();
        }

        var mutation = await _graphQlClient.MutateAsync("AddSubIssue", GraphQlMutations.AddSubIssue, new { issueId = parentIssueId.Value, subIssueId = childIssueId.Value }, cancellationToken).ConfigureAwait(false);
        if (mutation.IsFailure)
        {
            return mutation;
        }

        if (mutation.Value!.HasErrors)
        {
            return Result.Failure(mutation.Value.Errors.Select(e => e.Message));
        }

        return Result.Success();
    }

    public async Task<Result> AddLabelsAsync(GitHubRepositoryRef repository, GitHubNodeId issueId, IEnumerable<string> labelNames, CancellationToken cancellationToken)
    {
        var labelNameList = labelNames.Select(name => name.Trim()).Where(name => !string.IsNullOrWhiteSpace(name)).ToArray();
        if (!labelNameList.Any())
        {
            return Result.Success();
        }

        var labelsResult = await _graphQlClient.QueryAsync("Labels", GraphQlQueries.Labels, new { owner = repository.Owner, name = repository.Name, first = 100 }, cancellationToken).ConfigureAwait(false);
        if (labelsResult.IsFailure)
        {
            return labelsResult;
        }

        if (labelsResult.Value!.HasErrors)
        {
            return Result.Failure(labelsResult.Value.Errors.Select(e => e.Message));
        }

        var labelNodes = labelsResult.Value.Data.GetProperty("repository").GetProperty("labels").GetProperty("nodes").EnumerateArray();
        var labelIdMap = labelNodes.ToDictionary(node => node.GetProperty("name").GetString() ?? string.Empty, node => node.GetProperty("id").GetString() ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        var labelIds = labelNameList.Where(labelIdMap.ContainsKey).Select(name => labelIdMap[name]).ToArray();
        if (!labelIds.Any())
        {
            return Result.Success();
        }

        var mutation = await _graphQlClient.MutateAsync("AddLabelsToIssue", GraphQlMutations.AddLabelsToIssue, new { issueId = issueId.Value, labelIds }, cancellationToken).ConfigureAwait(false);
        if (mutation.IsFailure)
        {
            return mutation;
        }

        if (mutation.Value!.HasErrors)
        {
            return Result.Failure(mutation.Value.Errors.Select(e => e.Message));
        }

        return Result.Success();
    }

    public async Task<Result> SetMilestoneAsync(GitHubNodeId issueId, GitHubRepositoryRef repository, string milestoneTitle, CancellationToken cancellationToken)
    {
        var milestoneResult = await _milestoneService.ResolveMilestoneAsync(repository, milestoneTitle, cancellationToken).ConfigureAwait(false);
        if (milestoneResult.IsFailure)
        {
            return Result.Failure(milestoneResult.Errors);
        }

        // PR node IDs start with "PR_"; the updateIssue mutation rejects them — use updatePullRequest instead.
        var isPullRequest = issueId.Value.StartsWith("PR_", StringComparison.Ordinal);
        var mutation = isPullRequest
            ? await _graphQlClient.MutateAsync("SetPullRequestMilestone", GraphQlMutations.SetPullRequestMilestone, new { prId = issueId.Value, milestoneId = milestoneResult.Value?.Id }, cancellationToken).ConfigureAwait(false)
            : await _graphQlClient.MutateAsync("SetIssueMilestone", GraphQlMutations.SetIssueMilestone, new { issueId = issueId.Value, milestoneId = milestoneResult.Value?.Id }, cancellationToken).ConfigureAwait(false);
        if (mutation.IsFailure)
        {
            return mutation;
        }

        if (mutation.Value!.HasErrors)
        {
            return Result.Failure(mutation.Value.Errors.Select(e => e.Message));
        }

        return Result.Success();
    }

    public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repository, string label, CancellationToken cancellationToken)
        => _restClient.ListOpenIssuesByLabelAsync(repository, label, cancellationToken);

    public async Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef repository, string[]? states, CancellationToken cancellationToken)
    {
        var issueNumbers = new List<int>();
        string? cursor = null;
        var hasNextPage = true;
        var statesArg = states is { Length: > 0 } ? string.Join(", ", states.Select(s => s.ToUpperInvariant())) : "OPEN, CLOSED";
        var query = AllIssueNumbersQuery.Replace("STATES_PLACEHOLDER", statesArg);

        while (hasNextPage)
        {
            var variables = new { owner = repository.Owner, name = repository.Name, after = cursor };
            var result = await _graphQlClient.QueryAsync("AllIssueNumbers", query, variables, cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
                return Result<IReadOnlyList<int>>.Failure(result.Errors);

            if (result.Value!.HasErrors)
                return Result<IReadOnlyList<int>>.Failure(result.Value.Errors.Select(e => e.Message));

            var issuesNode = result.Value.Data.GetProperty("repository").GetProperty("issues");
            var pageInfo = issuesNode.GetProperty("pageInfo");

            foreach (var node in issuesNode.GetProperty("nodes").EnumerateArray())
                issueNumbers.Add(node.GetProperty("number").GetInt32());

            hasNextPage = pageInfo.GetProperty("hasNextPage").GetBoolean();
            cursor = hasNextPage ? pageInfo.GetProperty("endCursor").GetString() : null;
        }

        return Result<IReadOnlyList<int>>.Success(issueNumbers);
    }

    private const string AllIssueNumbersQuery = @"query AllIssueNumbers($owner: String!, $name: String!, $after: String) {
  repository(owner: $owner, name: $name) {
    issues(first: 100, after: $after, states: [STATES_PLACEHOLDER]) {
      pageInfo { hasNextPage endCursor }
      nodes { number }
    }
  }
}";

    public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repository, int issueNumber, string labelName, CancellationToken cancellationToken)
        => _restClient.RemoveLabelFromIssueAsync(repository, issueNumber, labelName, cancellationToken);

    public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef repository, int issueNumber, string body, CancellationToken cancellationToken)
        => _restClient.PostCommentAsync(repository, issueNumber, body, cancellationToken);

    public Task<Result> UpdateCommentAsync(GitHubRepositoryRef repository, long commentId, string body, CancellationToken cancellationToken)
        => _restClient.UpdateCommentAsync(repository, commentId, body, cancellationToken);

    public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef repository, int issueNumber, string marker, CancellationToken cancellationToken)
        => _restClient.FindCommentByMarkerAsync(repository, issueNumber, marker, cancellationToken);

    public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
        => _restClient.ListCommentsAsync(repository, issueNumber, cancellationToken);

    private static Result<GitHubIssueDetails> ParseIssueDetails(GitHubRepositoryRef repository, JsonElement issueElement)
    {
        var id = issueElement.GetProperty("id").GetString() ?? string.Empty;
        var number = issueElement.GetProperty("number").GetInt32();
        var title = issueElement.GetProperty("title").GetString() ?? string.Empty;
        var body = issueElement.GetProperty("body").GetString() ?? string.Empty;
        var state = issueElement.GetProperty("state").GetString() ?? string.Empty;
        var createdAt = issueElement.GetProperty("createdAt").GetDateTimeOffset();
        var updatedAt = issueElement.GetProperty("updatedAt").GetDateTimeOffset();
        var author = issueElement.TryGetProperty("author", out var authorElement) && authorElement.ValueKind == JsonValueKind.Object
            ? authorElement.GetProperty("login").GetString()
            : null;
        var nativeParentNumber = issueElement.TryGetProperty("parent", out var parentElement) && parentElement.ValueKind == JsonValueKind.Object
            ? parentElement.GetProperty("number").GetInt32()
            : (int?)null;

        var labels = issueElement.GetProperty("labels").GetProperty("nodes").EnumerateArray()
            .Select(node => new GitHubLabelInfo(node.GetProperty("name").GetString() ?? string.Empty, node.GetProperty("color").GetString() ?? string.Empty, node.TryGetProperty("description", out var desc) ? desc.GetString() : null))
            .ToArray();

        var milestone = issueElement.TryGetProperty("milestone", out var milestoneElement) && milestoneElement.ValueKind == JsonValueKind.Object
            ? new GitHubMilestoneInfo(
                milestoneElement.GetProperty("title").GetString() ?? string.Empty,
                milestoneElement.TryGetProperty("description", out var milestoneDescription) && milestoneDescription.ValueKind == JsonValueKind.String ? milestoneDescription.GetString() : null,
                milestoneElement.GetProperty("state").GetString() ?? string.Empty,
                milestoneElement.TryGetProperty("dueOn", out var dueOnElement) && dueOnElement.ValueKind == JsonValueKind.String ? dueOnElement.GetDateTimeOffset() : null,
                milestoneElement.TryGetProperty("id", out var milestoneIdElement) ? milestoneIdElement.GetString() : null)
            : null;

        var assignees = issueElement.GetProperty("assignees").GetProperty("nodes").EnumerateArray()
            .Select(node => node.GetProperty("login").GetString() ?? string.Empty).ToArray();

        var projectItems = issueElement.GetProperty("projectItems").GetProperty("nodes").EnumerateArray()
            .Select(node =>
            {
                var itemId = node.GetProperty("id").GetString() ?? string.Empty;
                var projectTitle = node.GetProperty("project").GetProperty("title").GetString() ?? string.Empty;
                // fieldValues nodes that did not match a known typed fragment come back as empty objects;
                // filter them out before accessing `field` to avoid KeyNotFoundException.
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

        return Result<GitHubIssueDetails>.Success(new GitHubIssueDetails(
            number,
            new GitHubNodeId(id),
            title,
            body,
            state,
            labels,
            milestone,
            assignees,
            repository,
            createdAt,
            updatedAt,
            author,
            projectItems,
            nativeParentNumber));
    }
}
