using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Services;

internal sealed class GitHubNodeIdResolver : IGitHubNodeIdResolver
{
    private readonly IGitHubGraphQlClient _graphQlClient;
    private readonly IGitHubRestClient _restClient;
    private readonly Dictionary<string, GitHubNodeId> _cache = new(StringComparer.OrdinalIgnoreCase);

    public GitHubNodeIdResolver(IGitHubGraphQlClient graphQlClient, IGitHubRestClient restClient)
    {
        _graphQlClient = graphQlClient;
        _restClient = restClient;
    }

    public async Task<Result<GitHubNodeId>> ResolveRepositoryNodeIdAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var cacheKey = $"repo:{repository.FullName}";
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return Result<GitHubNodeId>.Success(cached);
        }

        var request = await _graphQlClient.QueryAsync("RepositoryId", GraphQlQueries.RepositoryId, new { owner = repository.Owner, name = repository.Name }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return Result<GitHubNodeId>.Failure(request.Errors);
        }

        if (request.Value!.HasErrors)
        {
            return Result<GitHubNodeId>.Failure(request.Value.Errors.Select(e => e.Message));
        }

        var repoElement = request.Value.Data.GetProperty("repository");
        var repoId = repoElement.GetProperty("id").GetString();
        if (string.IsNullOrWhiteSpace(repoId))
        {
            return Result<GitHubNodeId>.Failure("Repository node ID could not be resolved.");
        }

        var nodeId = new GitHubNodeId(repoId);
        _cache[cacheKey] = nodeId;
        return Result<GitHubNodeId>.Success(nodeId);
    }

    public async Task<Result<GitHubNodeId>> ResolveIssueNodeIdAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
    {
        var cacheKey = $"issue:{repository.FullName}#{issueNumber}";
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return Result<GitHubNodeId>.Success(cached);
        }

        var request = await _graphQlClient.QueryAsync("IssueByNumber", GraphQlQueries.IssueByNumber, new { owner = repository.Owner, name = repository.Name, number = issueNumber }, cancellationToken).ConfigureAwait(false);
        if (request.IsSuccess && !request.Value!.HasErrors)
        {
            var issue = request.Value.Data.GetProperty("repository").GetProperty("issue");
            var nodeId = issue.GetProperty("id").GetString();
            if (!string.IsNullOrWhiteSpace(nodeId))
            {
                var result = new GitHubNodeId(nodeId);
                _cache[cacheKey] = result;
                return Result<GitHubNodeId>.Success(result);
            }
        }

        var fallback = await _restClient.ResolveIssueNodeIdAsync(repository, issueNumber, cancellationToken).ConfigureAwait(false);
        if (fallback.IsFailure)
        {
            return fallback;
        }

        _cache[cacheKey] = fallback.Value!;
        return fallback;
    }

    public async Task<Result<GitHubNodeId>> ResolvePullRequestNodeIdAsync(GitHubRepositoryRef repository, int pullRequestNumber, CancellationToken cancellationToken)
    {
        var cacheKey = $"pr:{repository.FullName}#{pullRequestNumber}";
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return Result<GitHubNodeId>.Success(cached);
        }

        var request = await _graphQlClient.QueryAsync("PullRequestByNumber", GraphQlQueries.PullRequestByNumber, new { owner = repository.Owner, name = repository.Name, number = pullRequestNumber }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return Result<GitHubNodeId>.Failure(request.Errors);
        }

        if (request.Value!.HasErrors)
        {
            return Result<GitHubNodeId>.Failure(request.Value.Errors.Select(e => e.Message));
        }

        var prElement = request.Value.Data.GetProperty("repository").GetProperty("pullRequest");
        var prId = prElement.GetProperty("id").GetString();
        if (string.IsNullOrWhiteSpace(prId))
        {
            return Result<GitHubNodeId>.Failure("Pull request node ID could not be resolved.");
        }

        var nodeId = new GitHubNodeId(prId);
        _cache[cacheKey] = nodeId;
        return Result<GitHubNodeId>.Success(nodeId);
    }

    public async Task<Result<GitHubNodeId>> ResolveProjectNodeIdAsync(string owner, string projectTitle, CancellationToken cancellationToken)
    {
        var cacheKey = $"project:{owner}:{projectTitle}";
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return Result<GitHubNodeId>.Success(cached);
        }

        var request = await _graphQlClient.QueryAsync("ProjectV2ByTitle", GraphQlQueries.ProjectV2ByTitle, new { owner, projectTitle }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return Result<GitHubNodeId>.Failure(request.Errors);
        }

        if (request.Value!.HasErrors)
        {
            return Result<GitHubNodeId>.Failure(request.Value.Errors.Select(e => e.Message));
        }

        var nodeId = FindProjectId(request.Value.Data, projectTitle);
        if (nodeId is null)
        {
            return Result<GitHubNodeId>.Failure($"Project '{projectTitle}' not found for owner '{owner}'.");
        }

        _cache[cacheKey] = new GitHubNodeId(nodeId);
        return Result<GitHubNodeId>.Success(new GitHubNodeId(nodeId));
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
                if (node.GetProperty("title").GetString() == projectTitle)
                {
                    return node.GetProperty("id").GetString();
                }
            }
        }

        return null;
    }
}
