using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Services;

internal sealed class GitHubLabelService : IGitHubLabelService
{
    private readonly IGitHubGraphQlClient _graphQlClient;
    private readonly IGitHubRestClient _restClient;

    public GitHubLabelService(IGitHubGraphQlClient graphQlClient, IGitHubRestClient restClient)
    {
        _graphQlClient = graphQlClient;
        _restClient = restClient;
    }

    public async Task<Result<IReadOnlyList<GitHubLabelInfo>>> ListLabelsAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var labels = new List<GitHubLabelInfo>();
        string? cursor = null;
        var hasNextPage = true;

        while (hasNextPage)
        {
            var response = await _graphQlClient.QueryAsync(
                "Labels",
                GraphQlQueries.Labels,
                new { owner = repository.Owner, name = repository.Name, after = cursor },
                cancellationToken).ConfigureAwait(false);

            if (response.IsFailure)
                return Result<IReadOnlyList<GitHubLabelInfo>>.Failure(response.Errors);

            if (response.Value!.HasErrors)
                return Result<IReadOnlyList<GitHubLabelInfo>>.Failure(response.Value.Errors.Select(e => e.Message));

            var labelsNode = response.Value.Data.GetProperty("repository").GetProperty("labels");
            var pageInfo = labelsNode.GetProperty("pageInfo");

            foreach (var node in labelsNode.GetProperty("nodes").EnumerateArray())
            {
                labels.Add(new GitHubLabelInfo(
                    node.GetProperty("name").GetString() ?? string.Empty,
                    node.GetProperty("color").GetString() ?? string.Empty,
                    node.TryGetProperty("description", out var description) ? description.GetString() : null,
                    node.GetProperty("id").GetString()));
            }

            hasNextPage = pageInfo.GetProperty("hasNextPage").GetBoolean();
            cursor = hasNextPage ? pageInfo.GetProperty("endCursor").GetString() : null;
        }

        return Result<IReadOnlyList<GitHubLabelInfo>>.Success(labels);
    }

    public async Task<Result> EnsureLabelsExistAsync(GitHubRepositoryRef repository, IEnumerable<GitHubLabelInfo> requiredLabels, CancellationToken cancellationToken)
    {
        var existingResult = await ListLabelsAsync(repository, cancellationToken).ConfigureAwait(false);
        if (existingResult.IsFailure)
        {
            return existingResult;
        }

        var existingNames = existingResult.Value!.Select(label => label.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var required in requiredLabels)
        {
            if (existingNames.Contains(required.Name))
            {
                continue;
            }

            var createResult = await _restClient.EnsureLabelMetadataAsync(repository, required, cancellationToken).ConfigureAwait(false);
            if (createResult.IsFailure)
            {
                return createResult;
            }
        }

        return Result.Success();
    }

    public async Task<Result> ApplyLabelsAsync(GitHubRepositoryRef repository, GitHubNodeId issueId, IEnumerable<string> labelNames, CancellationToken cancellationToken)
    {
        var labels = labelNames.ToArray();
        if (!labels.Any())
        {
            return Result.Success();
        }

        var localLabelsResult = await ListLabelsAsync(repository, cancellationToken).ConfigureAwait(false);
        if (localLabelsResult.IsFailure)
        {
            return localLabelsResult;
        }

        var labelIdMap = localLabelsResult.Value!.Where(label => !string.IsNullOrWhiteSpace(label.Id)).ToDictionary(label => label.Name, label => label.Id!, StringComparer.OrdinalIgnoreCase);
        var labelIds = labels.Where(labelIdMap.ContainsKey).Select(name => labelIdMap[name]).ToArray();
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

    public async Task<Result<IReadOnlyList<GitHubLabelInfo>>> DetectUnknownLabelsAsync(GitHubRepositoryRef repository, IEnumerable<string> configuredLabelNames, CancellationToken cancellationToken)
    {
        var existingResult = await ListLabelsAsync(repository, cancellationToken).ConfigureAwait(false);
        if (existingResult.IsFailure)
        {
            return existingResult;
        }

        var existing = existingResult.Value!;
        var configuredSet = configuredLabelNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = existing.Where(label => !configuredSet.Contains(label.Name)).ToArray();
        return Result<IReadOnlyList<GitHubLabelInfo>>.Success(unknown);
    }
}
