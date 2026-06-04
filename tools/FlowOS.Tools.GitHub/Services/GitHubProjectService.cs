using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Services;

internal sealed class GitHubProjectService : IGitHubProjectService
{
    private readonly IGitHubGraphQlClient _graphQlClient;
    private readonly IGitHubNodeIdResolver _nodeIdResolver;

    public GitHubProjectService(IGitHubGraphQlClient graphQlClient, IGitHubNodeIdResolver nodeIdResolver)
    {
        _graphQlClient = graphQlClient;
        _nodeIdResolver = nodeIdResolver;
    }

    public async Task<Result<GitHubProjectRef>> ResolveProjectAsync(string owner, string projectTitle, CancellationToken cancellationToken)
    {
        var request = await _graphQlClient.QueryAsync("ProjectV2ByTitle", GraphQlQueries.ProjectV2ByTitle, new { owner, projectTitle }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return Result<GitHubProjectRef>.Failure(request.Errors);
        }

        // Attempt to find the project in whatever data was returned.
        // GraphQL may return partial data with errors (e.g., org lookup fails for a user account).
        var projectId = request.Value!.Data.ValueKind != System.Text.Json.JsonValueKind.Undefined
            ? FindProjectId(request.Value.Data, projectTitle)
            : null;

        if (projectId is not null)
            return Result<GitHubProjectRef>.Success(new GitHubProjectRef(owner, projectTitle, new GitHubNodeId(projectId)));

        if (request.Value.HasErrors)
            return Result<GitHubProjectRef>.Failure(request.Value.Errors.Select(e => e.Message));

        return Result<GitHubProjectRef>.Failure($"Project '{projectTitle}' not found for owner '{owner}'.");
    }

    public async Task<Result<IReadOnlyList<GitHubProjectFieldDefinition>>> ListProjectFieldsAsync(GitHubProjectRef project, CancellationToken cancellationToken)
    {
        if (project.NodeId is null)
        {
            var projectResolve = await ResolveProjectAsync(project.Owner, project.Title, cancellationToken).ConfigureAwait(false);
            if (projectResolve.IsFailure)
            {
                return Result<IReadOnlyList<GitHubProjectFieldDefinition>>.Failure(projectResolve.Errors);
            }
            project = projectResolve.Value!;
        }

        var request = await _graphQlClient.QueryAsync("ProjectFields", GraphQlQueries.ProjectFields, new { projectId = project.NodeId!.Value }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return Result<IReadOnlyList<GitHubProjectFieldDefinition>>.Failure(request.Errors);
        }

        if (request.Value!.HasErrors)
        {
            return Result<IReadOnlyList<GitHubProjectFieldDefinition>>.Failure(request.Value.Errors.Select(e => e.Message));
        }

        var nodes = request.Value.Data.GetProperty("node").GetProperty("fields").GetProperty("nodes").EnumerateArray();
        var fields = nodes.Select(node => new GitHubProjectFieldDefinition(
            node.GetProperty("id").GetString() ?? string.Empty,
            node.GetProperty("name").GetString() ?? string.Empty,
            node.GetProperty("dataType").GetString() ?? string.Empty)).ToArray();

        return Result<IReadOnlyList<GitHubProjectFieldDefinition>>.Success(fields);
    }

    public async Task<Result<IReadOnlyList<GitHubProjectIssueItemInfo>>> ListIssueProjectItemsAsync(GitHubProjectRef project, CancellationToken cancellationToken)
    {
        if (project.NodeId is null)
        {
            var projectResolve = await ResolveProjectAsync(project.Owner, project.Title, cancellationToken).ConfigureAwait(false);
            if (projectResolve.IsFailure)
            {
                return Result<IReadOnlyList<GitHubProjectIssueItemInfo>>.Failure(projectResolve.Errors);
            }

            project = projectResolve.Value!;
        }

        var items = new List<GitHubProjectIssueItemInfo>();
        string? cursor = null;

        while (true)
        {
            var request = await _graphQlClient.QueryAsync(
                "ProjectItemsWithFieldValues",
                GraphQlQueries.ProjectItemsWithFieldValues,
                new { projectId = project.NodeId!.Value, after = cursor },
                cancellationToken).ConfigureAwait(false);

            if (request.IsFailure)
            {
                return Result<IReadOnlyList<GitHubProjectIssueItemInfo>>.Failure(request.Errors);
            }

            if (request.Value!.HasErrors)
            {
                return Result<IReadOnlyList<GitHubProjectIssueItemInfo>>.Failure(request.Value.Errors.Select(e => e.Message));
            }

            var itemsNode = request.Value.Data.GetProperty("node").GetProperty("items");
            foreach (var node in itemsNode.GetProperty("nodes").EnumerateArray())
            {
                var parsed = ParseIssueProjectItem(project.Title, node);
                if (parsed is not null)
                {
                    items.Add(parsed);
                }
            }

            var pageInfo = itemsNode.GetProperty("pageInfo");
            if (!pageInfo.GetProperty("hasNextPage").GetBoolean())
            {
                break;
            }

            cursor = pageInfo.GetProperty("endCursor").GetString();
            if (string.IsNullOrWhiteSpace(cursor))
            {
                break;
            }
        }

        return Result<IReadOnlyList<GitHubProjectIssueItemInfo>>.Success(items);
    }

    public async Task<Result<string>> AddItemToProjectAsync(GitHubProjectRef project, GitHubNodeId itemNodeId, CancellationToken cancellationToken)
    {
        if (project.NodeId is null)
        {
            var projectResolve = await ResolveProjectAsync(project.Owner, project.Title, cancellationToken).ConfigureAwait(false);
            if (projectResolve.IsFailure)
            {
                return Result<string>.Failure(projectResolve.Errors);
            }
            project = projectResolve.Value!;
        }

        var mutation = await _graphQlClient.MutateAsync("AddProjectItem", GraphQlMutations.AddProjectItem, new { projectId = project.NodeId!.Value, contentId = itemNodeId.Value }, cancellationToken).ConfigureAwait(false);
        if (mutation.IsFailure)
        {
            return Result<string>.Failure(mutation.Errors);
        }

        if (mutation.Value!.HasErrors)
        {
            var errors = mutation.Value.Errors.Select(e => e.Message).ToList();
            // "Could not resolve to a node with the global id of '...'" means the token can
            // look up the project but cannot read the issue content — it needs both `project`
            // AND `repo` (or `public_repo`) scopes. Surface an actionable message.
            if (errors.Any(e => e.Contains("Could not resolve to a node with the global id", StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add("FLOWOS_GITHUB_TOKEN lacks `repo` or `public_repo` scope. The addProjectV2ItemById mutation requires both `project` and `repo` scopes. Update the PAT at github.com/settings/tokens.");
            }
            return Result<string>.Failure(errors);
        }

        var itemId = mutation.Value.Data
            .GetProperty("addProjectV2ItemById")
            .GetProperty("item")
            .GetProperty("id")
            .GetString();

        if (string.IsNullOrWhiteSpace(itemId))
            return Result<string>.Failure("AddProjectItem mutation did not return a project item id.");

        return Result<string>.Success(itemId);
    }

    public async Task<Result> SetProjectFieldValueAsync(string projectItemId, string fieldName, string value, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(projectItemId))
        {
            return Result.Failure("projectItemId is required.");
        }

        if (string.IsNullOrWhiteSpace(fieldName))
        {
            return Result.Failure("fieldName is required.");
        }

        var request = await _graphQlClient.QueryAsync("ProjectItemDetails", GraphQlQueries.ProjectItemDetails, new { itemId = projectItemId }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return Result.Failure(request.Errors);
        }

        if (request.Value!.HasErrors)
        {
            return Result.Failure(request.Value.Errors.Select(e => e.Message));
        }

        var node = request.Value.Data.GetProperty("node");
        if (node.ValueKind != JsonValueKind.Object)
        {
            return Result.Failure($"Project item '{projectItemId}' not found.");
        }

        var projectElement = node.GetProperty("project");
        var projectId = projectElement.GetProperty("id").GetString();
        if (string.IsNullOrWhiteSpace(projectId))
        {
            return Result.Failure("Project id not resolved from project item.");
        }

        string? fieldId = null;
        string? dataType = null;
        string? resolvedOptionId = null;

        foreach (var f in projectElement.GetProperty("fields").GetProperty("nodes").EnumerateArray())
        {
            var name = f.GetProperty("name").GetString();
            if (!string.Equals(name, fieldName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            fieldId = f.GetProperty("id").GetString();
            dataType = f.GetProperty("dataType").GetString();

            if (string.Equals(dataType, "SINGLE_SELECT", StringComparison.OrdinalIgnoreCase)
                && f.TryGetProperty("options", out var optionsElement))
            {
                foreach (var option in optionsElement.EnumerateArray())
                {
                    if (string.Equals(option.GetProperty("name").GetString(), value, StringComparison.OrdinalIgnoreCase))
                    {
                        resolvedOptionId = option.GetProperty("id").GetString();
                        break;
                    }
                }
            }

            break;
        }

        if (fieldId is null || dataType is null)
        {
            return Result.Failure($"Project field '{fieldName}' not found on project.");
        }

        object? fieldValue = dataType.ToUpperInvariant() switch
        {
            "TEXT" or "TITLE" => new { text = value },
            "NUMBER" when double.TryParse(value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var num) => new { number = num },
            "NUMBER" => null,
            "DATE" => new { date = value },
            "SINGLE_SELECT" when resolvedOptionId is not null => new { singleSelectOptionId = resolvedOptionId },
            "SINGLE_SELECT" => null,
            _ => null
        };

        if (fieldValue is null)
        {
            return dataType.ToUpperInvariant() switch
            {
                "NUMBER" => Result.Failure($"Value '{value}' is not a valid number for field '{fieldName}'."),
                "SINGLE_SELECT" => Result.Failure($"Option '{value}' not found in single-select field '{fieldName}'."),
                _ => Result.Failure($"Unsupported field type '{dataType}' for field '{fieldName}'. Supported types: TEXT, NUMBER, DATE, SINGLE_SELECT.")
            };
        }

        var mutation = await _graphQlClient.MutateAsync(
            "UpdateProjectFieldValue",
            GraphQlMutations.UpdateProjectFieldValue,
            new { projectId, itemId = projectItemId, fieldId, value = fieldValue },
            cancellationToken).ConfigureAwait(false);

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

    public async Task<Result<bool>> CheckProjectWriteCapabilityAsync(GitHubProjectRef project, CancellationToken cancellationToken)
    {
        // Read capability is a prerequisite for write. If we can resolve the project, assume write access.
        // Definitive write-only check requires inspecting the x-oauth-scopes response header,
        // which is not surfaced by IGitHubGraphQlClient. Treat read success as write-capable.
        var resolveResult = await ResolveProjectAsync(project.Owner, project.Title, cancellationToken).ConfigureAwait(false);

        if (resolveResult.IsFailure)
            return Result<bool>.Success(false);

        return Result<bool>.Success(true);
    }

    public async Task<Result> ValidateProjectAssignmentAsync(GitHubRepositoryRef repository, int issueNumber, string requiredProjectTitle, CancellationToken cancellationToken)
    {
        var request = await _graphQlClient.QueryAsync("IssueByNumber", GraphQlQueries.IssueByNumber, new { owner = repository.Owner, name = repository.Name, number = issueNumber }, cancellationToken).ConfigureAwait(false);
        if (request.IsFailure)
        {
            return request;
        }

        if (request.Value!.HasErrors)
        {
            return Result.Failure(request.Value.Errors.Select(e => e.Message));
        }

        var projectItems = request.Value.Data.GetProperty("repository").GetProperty("issue").GetProperty("projectItems").GetProperty("nodes").EnumerateArray();
        var match = projectItems.Any(n => string.Equals(n.GetProperty("project").GetProperty("title").GetString(), requiredProjectTitle, StringComparison.OrdinalIgnoreCase));
        return match ? Result.Success() : Result.Failure($"Issue {issueNumber} is not assigned to project '{requiredProjectTitle}'.");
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

    private static GitHubProjectIssueItemInfo? ParseIssueProjectItem(string projectTitle, JsonElement node)
    {
        if (!node.TryGetProperty("content", out var content)
            || content.ValueKind != JsonValueKind.Object
            || !content.TryGetProperty("__typename", out var typeElement)
            || !string.Equals(typeElement.GetString(), "Issue", StringComparison.Ordinal)
            || !content.TryGetProperty("number", out var numberElement))
        {
            return null;
        }

        var itemId = node.TryGetProperty("id", out var idElement)
            ? idElement.GetString() ?? string.Empty
            : string.Empty;
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return null;
        }

        var fieldValues = ParseProjectFieldValues(node);
        return new GitHubProjectIssueItemInfo(
            numberElement.GetInt32(),
            new GitHubProjectItemInfo(itemId, projectTitle, fieldValues));
    }

    private static Dictionary<string, string> ParseProjectFieldValues(JsonElement node)
    {
        var fieldValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!node.TryGetProperty("fieldValues", out var fieldValuesElement)
            || !fieldValuesElement.TryGetProperty("nodes", out var fieldNodes))
        {
            return fieldValues;
        }

        foreach (var fieldNode in fieldNodes.EnumerateArray())
        {
            if (!fieldNode.TryGetProperty("field", out var fieldElement)
                || fieldElement.ValueKind != JsonValueKind.Object
                || !fieldElement.TryGetProperty("name", out var fieldNameElement))
            {
                continue;
            }

            var fieldName = fieldNameElement.GetString();
            if (string.IsNullOrWhiteSpace(fieldName))
            {
                continue;
            }

            string? value = null;
            if (fieldNode.TryGetProperty("text", out var textElement))
                value = textElement.GetString();
            else if (fieldNode.TryGetProperty("name", out var nameElement))
                value = nameElement.GetString();
            else if (fieldNode.TryGetProperty("title", out var titleElement))
                value = titleElement.GetString();
            else if (fieldNode.TryGetProperty("date", out var dateElement))
                value = dateElement.GetString();
            else if (fieldNode.TryGetProperty("number", out var numberElement))
                value = numberElement.GetRawText();

            if (!string.IsNullOrWhiteSpace(value))
            {
                fieldValues[fieldName] = value;
            }
        }

        return fieldValues;
    }
}
