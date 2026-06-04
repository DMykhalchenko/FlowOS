using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Defaults;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.ProjectFields;
using FlowOS.Tools.GitHub.ProjectFields.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record DetectProjectFieldDriftCommand(
    GitHubRepositoryRef Repository,
    string ProjectTitle,
    string? ProjectFieldMapPath);

public sealed class DetectProjectFieldDriftOperation
{
    private readonly IGitHubProjectService _projectService;
    private readonly IGitHubGraphQlClient _repoGraphQlClient;
    private readonly IGitHubGraphQlClient _projectGraphQlClient;
    private readonly IFlowOSProjectFieldMapReader _fieldMapReader;

    private static readonly HashSet<string> SupportedFieldTypes =
        new(StringComparer.OrdinalIgnoreCase) { "SingleSelect", "Text" };

    public DetectProjectFieldDriftOperation(
        IGitHubProjectService projectService,
        IGitHubGraphQlClient repoGraphQlClient,
        IGitHubGraphQlClient projectGraphQlClient,
        IFlowOSProjectFieldMapReader fieldMapReader)
    {
        _projectService = projectService;
        _repoGraphQlClient = repoGraphQlClient;
        _projectGraphQlClient = projectGraphQlClient;
        _fieldMapReader = fieldMapReader;
    }

    public async Task<Result<ProjectFieldDriftReport>> ExecuteAsync(
        DetectProjectFieldDriftCommand command, CancellationToken cancellationToken)
    {
        FlowOSProjectFieldMap fieldMap;
        if (command.ProjectFieldMapPath is not null && File.Exists(command.ProjectFieldMapPath))
        {
            var mapResult = await _fieldMapReader.ReadAsync(command.ProjectFieldMapPath, cancellationToken).ConfigureAwait(false);
            if (mapResult.IsFailure)
                return Result<ProjectFieldDriftReport>.Failure(mapResult.Errors);
            fieldMap = mapResult.Value!;
        }
        else
        {
            fieldMap = FlowOSProjectFieldDefaults.Build();
        }

        GitHubProjectRef project;
        if (!string.IsNullOrWhiteSpace(fieldMap.ProjectNodeId))
        {
            project = new GitHubProjectRef(
                command.Repository.Owner,
                command.ProjectTitle,
                new GitHubNodeId(fieldMap.ProjectNodeId));
        }
        else
        {
            var projectResult = await _projectService.ResolveProjectAsync(
                command.Repository.Owner, command.ProjectTitle, cancellationToken).ConfigureAwait(false);

            if (projectResult.IsFailure)
                return Result<ProjectFieldDriftReport>.Failure(projectResult.Errors);

            project = projectResult.Value!;
        }

        // Fetch lean project items — hard fail; do not infer absence from an empty result.
        var leanItemsResult = await FetchLeanProjectItemsAsync(
            project.NodeId!.Value, cancellationToken).ConfigureAwait(false);

        if (leanItemsResult.IsFailure)
            return Result<ProjectFieldDriftReport>.Failure(leanItemsResult.Errors);

        var leanItems = leanItemsResult.Value!;
        var issueNumbers = leanItems.Select(i => i.IssueNumber).Distinct().ToArray();

        // Fetch issue metadata separately and join by issue number.
        var metadataResult = await FetchIssueMetadataAsync(
            command.Repository.Owner, command.Repository.Name, issueNumbers, cancellationToken).ConfigureAwait(false);

        if (metadataResult.IsFailure)
            return Result<ProjectFieldDriftReport>.Failure(metadataResult.Errors);

        var metadata = metadataResult.Value!;

        var findings = new List<ProjectFieldDriftFinding>();

        foreach (var lean in leanItems)
        {
            metadata.TryGetValue(lean.IssueNumber, out var meta);

            var item = new ProjectItemData(
                lean.IssueNumber,
                meta?.Title ?? string.Empty,
                meta?.Body,
                meta?.Milestone,
                meta?.Labels ?? [],
                lean.FieldValues,
                lean.NodeId);

            findings.AddRange(DetectFieldDrift(item, fieldMap.Fields));
        }

        var report = new ProjectFieldDriftReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.Repository.Owner,
            Repository = command.Repository.Name,
            ProjectTitle = command.ProjectTitle,
            ProjectNodeId = project.NodeId?.Value,
            Findings = findings.OrderBy(f => f.IssueNumber).ThenBy(f => f.FieldName).ToArray(),
            Warnings = [],
        };

        return Result<ProjectFieldDriftReport>.Success(report);
    }

    private static IReadOnlyList<ProjectFieldDriftFinding> DetectFieldDrift(
        ProjectItemData item, IReadOnlyList<FlowOSProjectFieldDefinition> configuredFields)
    {
        var findings = new List<ProjectFieldDriftFinding>();
        var inferred = IssueFieldValueInferrer.Infer(item.Labels, item.Milestone, item.Body);

        foreach (var field in configuredFields)
        {
            if (!SupportedFieldTypes.Contains(field.FieldType))
            {
                findings.Add(new ProjectFieldDriftFinding
                {
                    IssueNumber = item.IssueNumber,
                    IssueTitle = item.Title,
                    ProjectItemId = item.NodeId,
                    FieldName = field.Name,
                    FieldType = field.FieldType,
                    FindingType = ProjectFieldFindingType.Unsupported,
                    Message = $"Field '{field.Name}' has unsupported type '{field.FieldType}' — skipped in Phase 1.",
                });
                continue;
            }

            inferred.TryGetValue(field.Name, out var expectedValue);
            item.FieldValues.TryGetValue(field.Name, out var actualValue);

            if (expectedValue is null)
                continue;

            if (actualValue is null)
            {
                findings.Add(new ProjectFieldDriftFinding
                {
                    IssueNumber = item.IssueNumber,
                    IssueTitle = item.Title,
                    ProjectItemId = item.NodeId,
                    FieldName = field.Name,
                    FieldType = field.FieldType,
                    FindingType = ProjectFieldFindingType.Missing,
                    ExpectedValue = expectedValue,
                    ActualValue = null,
                    Message = $"Field '{field.Name}' is empty; expected '{expectedValue}' inferred from issue metadata.",
                    FieldNodeId = field.FieldNodeId,
                    OptionNodeIds = field.OptionNodeIds,
                });
            }
            else if (!string.Equals(actualValue, expectedValue, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new ProjectFieldDriftFinding
                {
                    IssueNumber = item.IssueNumber,
                    IssueTitle = item.Title,
                    ProjectItemId = item.NodeId,
                    FieldName = field.Name,
                    FieldType = field.FieldType,
                    FindingType = ProjectFieldFindingType.Mismatch,
                    ExpectedValue = expectedValue,
                    ActualValue = actualValue,
                    Message = $"Field '{field.Name}' is '{actualValue}'; expected '{expectedValue}' inferred from issue metadata.",
                    FieldNodeId = field.FieldNodeId,
                    OptionNodeIds = field.OptionNodeIds,
                });
            }
        }

        return findings;
    }

    // ---- Project items (lean) ----

    private async Task<Result<List<LeanProjectItem>>> FetchLeanProjectItemsAsync(
        string projectNodeId, CancellationToken cancellationToken)
    {
        var items = new List<LeanProjectItem>();
        string? cursor = null;

        while (true)
        {
            var result = await _projectGraphQlClient.QueryAsync(
                "ProjectItemsWithFieldValues",
                GraphQlQueries.ProjectItemsWithFieldValues,
                new { projectId = projectNodeId, after = cursor },
                cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
                return Result<List<LeanProjectItem>>.Failure(result.Errors);

            if (result.Value!.HasErrors)
                return Result<List<LeanProjectItem>>.Failure(
                    result.Value.Errors.Select(e => e.Message));

            var itemsNode = result.Value.Data
                .GetProperty("node")
                .GetProperty("items");

            var pageInfo = itemsNode.GetProperty("pageInfo");
            var hasNextPage = pageInfo.GetProperty("hasNextPage").GetBoolean();
            cursor = pageInfo.GetProperty("endCursor").GetString();

            foreach (var node in itemsNode.GetProperty("nodes").EnumerateArray())
            {
                var parsed = ParseLeanProjectItem(node);
                if (parsed is not null)
                    items.Add(parsed);
            }

            if (!hasNextPage || cursor is null)
                break;
        }

        return Result<List<LeanProjectItem>>.Success(items);
    }

    private static LeanProjectItem? ParseLeanProjectItem(JsonElement node)
    {
        if (!node.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object)
            return null;

        if (!content.TryGetProperty("__typename", out var typeEl)
            || !string.Equals(typeEl.GetString(), "Issue", StringComparison.Ordinal))
            return null;

        if (!content.TryGetProperty("number", out var numberEl))
            return null;

        var nodeId = node.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(nodeId))
            return null;

        var fieldValues = ParseFieldValues(node);
        return new LeanProjectItem(nodeId, numberEl.GetInt32(), fieldValues);
    }

    // ---- Issue metadata (separate fetch, joined by number) ----

    private const int MetadataBatchSize = 50;

    private async Task<Result<Dictionary<int, IssueMetadata>>> FetchIssueMetadataAsync(
        string owner, string repo, int[] numbers, CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, IssueMetadata>();

        for (var i = 0; i < numbers.Length; i += MetadataBatchSize)
        {
            var batch = numbers.Skip(i).Take(MetadataBatchSize).ToArray();
            var query = BuildIssueMetadataBatchQuery(batch);

            var queryResult = await _repoGraphQlClient.QueryAsync(
                "IssueMetadataBatch",
                query,
                new { owner, name = repo },
                cancellationToken).ConfigureAwait(false);

            if (queryResult.IsFailure)
                return Result<Dictionary<int, IssueMetadata>>.Failure(queryResult.Errors);

            if (queryResult.Value!.HasErrors)
                return Result<Dictionary<int, IssueMetadata>>.Failure(
                    queryResult.Value.Errors.Select(e => e.Message));

            var repoEl = queryResult.Value.Data.GetProperty("repository");

            foreach (var n in batch)
            {
                if (!repoEl.TryGetProperty($"i{n}", out var issueEl)
                    || issueEl.ValueKind != JsonValueKind.Object)
                    continue;

                result[n] = ParseIssueMetadata(issueEl);
            }
        }

        return Result<Dictionary<int, IssueMetadata>>.Success(result);
    }

    private static string BuildIssueMetadataBatchQuery(int[] numbers)
    {
        var sb = new StringBuilder();
        sb.Append("query IssueMetadataBatch($owner: String!, $name: String!) { repository(owner: $owner, name: $name) {");
        foreach (var n in numbers)
            sb.Append($" i{n}: issue(number: {n}) {{ number title body labels(first: 20) {{ nodes {{ name }} }} milestone {{ title }} }}");
        sb.Append(" } }");
        return sb.ToString();
    }

    private static IssueMetadata ParseIssueMetadata(JsonElement issueEl)
    {
        var title = issueEl.TryGetProperty("title", out var tEl) ? tEl.GetString() ?? string.Empty : string.Empty;
        var body = issueEl.TryGetProperty("body", out var bEl) ? bEl.GetString() : null;

        string? milestone = null;
        if (issueEl.TryGetProperty("milestone", out var mEl) && mEl.ValueKind == JsonValueKind.Object)
            milestone = mEl.TryGetProperty("title", out var mtEl) ? mtEl.GetString() : null;

        var labels = new List<string>();
        if (issueEl.TryGetProperty("labels", out var labelsEl)
            && labelsEl.TryGetProperty("nodes", out var labelNodes))
        {
            foreach (var lNode in labelNodes.EnumerateArray())
            {
                var name = lNode.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                if (name is not null)
                    labels.Add(name);
            }
        }

        return new IssueMetadata(title, body, milestone, labels);
    }

    // ---- Field value parsing (shared) ----

    private static Dictionary<string, string> ParseFieldValues(JsonElement node)
    {
        var fieldValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (!node.TryGetProperty("fieldValues", out var fvEl)
            || !fvEl.TryGetProperty("nodes", out var fvNodes))
            return fieldValues;

        foreach (var fvNode in fvNodes.EnumerateArray())
        {
            if (!fvNode.TryGetProperty("field", out var fieldEl))
                continue;

            string? fieldName = null;
            if (fieldEl.TryGetProperty("name", out var fnEl))
                fieldName = fnEl.GetString();

            if (fieldName is null)
                continue;

            string? value = null;
            if (fvNode.TryGetProperty("text", out var textEl))
                value = textEl.GetString();
            else if (fvNode.TryGetProperty("name", out var nameEl))
                value = nameEl.GetString();

            if (value is not null)
                fieldValues[fieldName] = value;
        }

        return fieldValues;
    }

    // ---- Models ----

    private sealed record LeanProjectItem(string NodeId, int IssueNumber, Dictionary<string, string> FieldValues);

    private sealed record IssueMetadata(
        string Title,
        string? Body,
        string? Milestone,
        IReadOnlyList<string> Labels);

    private sealed record ProjectItemData(
        int IssueNumber,
        string Title,
        string? Body,
        string? Milestone,
        IReadOnlyList<string> Labels,
        Dictionary<string, string> FieldValues,
        string? NodeId);
}
