using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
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
    string ProjectFieldMapPath);

public sealed class DetectProjectFieldDriftOperation
{
    private readonly IGitHubProjectService _projectService;
    private readonly IGitHubGraphQlClient _graphQlClient;
    private readonly IFlowOSProjectFieldMapReader _fieldMapReader;

    private static readonly HashSet<string> SupportedFieldTypes =
        new(StringComparer.OrdinalIgnoreCase) { "SingleSelect", "Text" };

    public DetectProjectFieldDriftOperation(
        IGitHubProjectService projectService,
        IGitHubGraphQlClient graphQlClient,
        IFlowOSProjectFieldMapReader fieldMapReader)
    {
        _projectService = projectService;
        _graphQlClient = graphQlClient;
        _fieldMapReader = fieldMapReader;
    }

    public async Task<Result<ProjectFieldDriftReport>> ExecuteAsync(
        DetectProjectFieldDriftCommand command, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();

        var mapResult = await _fieldMapReader.ReadAsync(command.ProjectFieldMapPath, cancellationToken).ConfigureAwait(false);
        if (mapResult.IsFailure)
            return Result<ProjectFieldDriftReport>.Failure(mapResult.Errors);

        var fieldMap = mapResult.Value!;

        var projectResult = await _projectService.ResolveProjectAsync(
            command.Repository.Owner, command.ProjectTitle, cancellationToken).ConfigureAwait(false);

        if (projectResult.IsFailure)
            return Result<ProjectFieldDriftReport>.Failure(projectResult.Errors);

        var project = projectResult.Value!;

        var items = await FetchAllProjectItemsAsync(project.NodeId!.Value, warnings, cancellationToken).ConfigureAwait(false);
        var findings = new List<ProjectFieldDriftFinding>();

        foreach (var item in items)
        {
            var issueFindings = DetectFieldDrift(item, fieldMap.Fields);
            findings.AddRange(issueFindings);
        }

        var report = new ProjectFieldDriftReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.Repository.Owner,
            Repository = command.Repository.Name,
            ProjectTitle = command.ProjectTitle,
            ProjectNodeId = project.NodeId?.Value,
            Findings = findings.OrderBy(f => f.IssueNumber).ThenBy(f => f.FieldName).ToArray(),
            Warnings = warnings,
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
                });
            }
        }

        return findings;
    }

    private async Task<List<ProjectItemData>> FetchAllProjectItemsAsync(
        string projectNodeId, List<string> warnings, CancellationToken cancellationToken)
    {
        var items = new List<ProjectItemData>();
        string? cursor = null;

        while (true)
        {
            var result = await _graphQlClient.QueryAsync(
                "ProjectItemsWithFieldValues",
                GraphQlQueries.ProjectItemsWithFieldValues,
                new { projectId = projectNodeId, after = cursor },
                cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
            {
                warnings.Add($"Failed to fetch project items: {string.Join("; ", result.Errors)}");
                break;
            }

            if (result.Value!.HasErrors)
            {
                warnings.Add($"GraphQL errors fetching project items: {string.Join("; ", result.Value.Errors.Select(e => e.Message))}");
                break;
            }

            var itemsNode = result.Value.Data
                .GetProperty("node")
                .GetProperty("items");

            var pageInfo = itemsNode.GetProperty("pageInfo");
            var hasNextPage = pageInfo.GetProperty("hasNextPage").GetBoolean();
            cursor = pageInfo.GetProperty("endCursor").GetString();

            foreach (var node in itemsNode.GetProperty("nodes").EnumerateArray())
            {
                var parsed = ParseProjectItem(node);
                if (parsed is not null)
                    items.Add(parsed);
            }

            if (!hasNextPage || cursor is null)
                break;
        }

        return items;
    }

    private static ProjectItemData? ParseProjectItem(JsonElement node)
    {
        if (!node.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object)
            return null;

        if (!content.TryGetProperty("number", out var numberEl))
            return null;

        var issueNumber = numberEl.GetInt32();
        var title = content.TryGetProperty("title", out var titleEl) ? titleEl.GetString() ?? string.Empty : string.Empty;
        var body = content.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() : null;
        string? milestone = null;

        if (content.TryGetProperty("milestone", out var milestoneEl) && milestoneEl.ValueKind == JsonValueKind.Object)
            milestone = milestoneEl.TryGetProperty("title", out var mtEl) ? mtEl.GetString() : null;

        var labels = new List<string>();
        if (content.TryGetProperty("labels", out var labelsEl) && labelsEl.TryGetProperty("nodes", out var labelNodes))
        {
            foreach (var lNode in labelNodes.EnumerateArray())
            {
                var name = lNode.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                if (name is not null)
                    labels.Add(name);
            }
        }

        var fieldValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (node.TryGetProperty("fieldValues", out var fvEl) && fvEl.TryGetProperty("nodes", out var fvNodes))
        {
            foreach (var fvNode in fvNodes.EnumerateArray())
            {
                if (!fvNode.TryGetProperty("field", out var fieldEl))
                    continue;

                string? fieldName = null;
                foreach (var nameProp in new[] { "name" })
                {
                    if (fieldEl.TryGetProperty(nameProp, out var fnEl))
                    {
                        fieldName = fnEl.GetString();
                        break;
                    }
                }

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
        }

        var nodeId = node.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
        return new ProjectItemData(issueNumber, title, body, milestone, labels, fieldValues, nodeId);
    }

    private sealed record ProjectItemData(
        int IssueNumber,
        string Title,
        string? Body,
        string? Milestone,
        IReadOnlyList<string> Labels,
        Dictionary<string, string> FieldValues,
        string? NodeId);
}
