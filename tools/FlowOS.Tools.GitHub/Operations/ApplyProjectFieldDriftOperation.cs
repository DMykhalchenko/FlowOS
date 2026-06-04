using System.Text.Json;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.ProjectFields.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ApplyProjectFieldDriftCommand(
    ProjectFieldDriftPlan Plan,
    bool Confirm);

public sealed record ProjectFieldApplyResult
{
    public int IssueNumber { get; init; }
    public string FieldName { get; init; } = string.Empty;
    public string? Value { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? Reason { get; init; }
}

public sealed record ProjectFieldApplySummary
{
    public string GeneratedAt { get; init; } = string.Empty;
    public bool DryRun { get; init; }
    public int Applied { get; init; }
    public int Skipped { get; init; }
    /// <summary>
    /// Pre-flight failures: option not found, field not found.
    /// These are expected schema-gap conditions, not runtime errors.
    /// Exit code is NOT affected by this count.
    /// </summary>
    public int Unresolvable { get; init; }
    /// <summary>
    /// Runtime mutation errors (GraphQL failure, network, etc).
    /// Exit code is non-zero when this count is greater than zero.
    /// </summary>
    public int Failed { get; init; }
    public IReadOnlyList<ProjectFieldApplyResult> Results { get; init; } = Array.Empty<ProjectFieldApplyResult>();
}

/// <summary>
/// Applies SafeToApply Phase 2A project field actions from a plan.
/// Field IDs and option IDs are resolved once from the project before any mutations,
/// avoiding per-item round-trips to ProjectItemDetails.
/// </summary>
public sealed class ApplyProjectFieldDriftOperation
{
    private readonly IGitHubGraphQlClient _graphQlClient;

    public ApplyProjectFieldDriftOperation(IGitHubGraphQlClient graphQlClient)
    {
        _graphQlClient = graphQlClient;
    }

    public async Task<Result<ProjectFieldApplySummary>> ExecuteAsync(
        ApplyProjectFieldDriftCommand command, CancellationToken cancellationToken)
    {
        var plan = command.Plan;

        if (string.IsNullOrWhiteSpace(plan.ProjectNodeId))
            return Result<ProjectFieldApplySummary>.Failure(
                "Plan does not carry a ProjectNodeId. Re-run 'project fields detect' and 'project fields plan' to regenerate a plan that includes the project node ID.");

        // --- Partition actions ---
        // SafeToApply: always eligible. RequiresConfirmation: eligible only when --confirm is explicit.
        // ManualOnly: never auto-applied regardless of flags.
        var candidates = plan.Actions
            .Where(a => a.Classification == ProjectFieldActionClassification.SafeToApply
                     || (command.Confirm && a.Classification == ProjectFieldActionClassification.RequiresConfirmation))
            .Where(a => PlanProjectFieldDriftOperation.IsApprovedForApply(a.FieldName)
                     && !string.IsNullOrWhiteSpace(a.ExpectedValue))
            .ToArray();

        var policySkipped = plan.Actions
            .Except(candidates)
            .ToArray();

        // --- Resolve field + option IDs — use embedded defaults when available ---
        // When every candidate action carries a FieldNodeId (populated by detect from defaults),
        // build the lookup directly and skip the ProjectFieldsWithOptions API call.
        var fieldDefs = TryBuildFieldDefsFromEmbedded(candidates);
        if (fieldDefs is null)
        {
            var resolveResult = await ResolveFieldDefinitionsAsync(plan.ProjectNodeId, cancellationToken)
                .ConfigureAwait(false);
            if (resolveResult.IsFailure)
                return Result<ProjectFieldApplySummary>.Failure(resolveResult.Errors);
            fieldDefs = resolveResult.Value!;
        }

        var results = new List<ProjectFieldApplyResult>();

        // --- Process policy-skipped (ManualOnly, and RequiresConfirmation without --confirm) ---
        foreach (var action in policySkipped)
        {
            results.Add(new ProjectFieldApplyResult
            {
                IssueNumber = action.IssueNumber,
                FieldName = action.FieldName,
                Value = action.ExpectedValue,
                Status = "Skipped",
                Reason = $"[{action.Classification}] {action.ClassificationReason}",
            });
        }

        // --- Process candidates ---
        foreach (var action in candidates)
        {
            // Validate project item ID
            if (string.IsNullOrWhiteSpace(action.ProjectItemId))
            {
                results.Add(new ProjectFieldApplyResult
                {
                    IssueNumber = action.IssueNumber,
                    FieldName = action.FieldName,
                    Value = action.ExpectedValue,
                    Status = "Skipped",
                    Reason = "Project item ID missing. Re-run 'project fields detect' to refresh.",
                });
                continue;
            }

            // Resolve field definition
            if (!fieldDefs.TryGetValue(action.FieldName, out var fieldDef))
            {
                results.Add(new ProjectFieldApplyResult
                {
                    IssueNumber = action.IssueNumber,
                    FieldName = action.FieldName,
                    Value = action.ExpectedValue,
                    Status = "Unresolvable",
                    Reason = $"Field '{action.FieldName}' not found in project. Add it in GitHub Project settings.",
                });
                continue;
            }

            // Resolve option ID for SingleSelect
            string? resolvedOptionId = null;
            if (string.Equals(fieldDef.DataType, "SINGLE_SELECT", StringComparison.OrdinalIgnoreCase))
            {
                if (!fieldDef.Options.TryGetValue(action.ExpectedValue!, out resolvedOptionId))
                {
                    var available = string.Join(", ", fieldDef.Options.Keys.OrderBy(k => k));
                    results.Add(new ProjectFieldApplyResult
                    {
                        IssueNumber = action.IssueNumber,
                        FieldName = action.FieldName,
                        Value = action.ExpectedValue,
                        Status = "Unresolvable",
                        Reason = $"Option '{action.ExpectedValue}' not in project field '{action.FieldName}'. Add this option in GitHub Project settings. Available: {available}",
                    });
                    continue;
                }
            }

            // Dry-run: validation passed, would apply
            if (!command.Confirm)
            {
                results.Add(new ProjectFieldApplyResult
                {
                    IssueNumber = action.IssueNumber,
                    FieldName = action.FieldName,
                    Value = action.ExpectedValue,
                    Status = "DryRun",
                    Reason = "Pass --confirm to apply.",
                });
                continue;
            }

            // Live apply
            var mutResult = await MutateFieldAsync(
                plan.ProjectNodeId!,
                action.ProjectItemId,
                fieldDef.FieldId,
                fieldDef.DataType,
                action.ExpectedValue!,
                resolvedOptionId,
                cancellationToken).ConfigureAwait(false);

            if (mutResult.IsSuccess)
            {
                results.Add(new ProjectFieldApplyResult
                {
                    IssueNumber = action.IssueNumber,
                    FieldName = action.FieldName,
                    Value = action.ExpectedValue,
                    Status = "Applied",
                });
            }
            else
            {
                results.Add(new ProjectFieldApplyResult
                {
                    IssueNumber = action.IssueNumber,
                    FieldName = action.FieldName,
                    Value = action.ExpectedValue,
                    Status = "Failed",
                    Reason = string.Join("; ", mutResult.Errors),
                });
            }
        }

        var summary = new ProjectFieldApplySummary
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            DryRun = !command.Confirm,
            Applied      = results.Count(r => r.Status == "Applied"),
            Skipped      = results.Count(r => r.Status is "Skipped" or "DryRun"),
            Unresolvable = results.Count(r => r.Status == "Unresolvable"),
            Failed       = results.Count(r => r.Status == "Failed"),
            Results = results.OrderBy(r => r.IssueNumber).ThenBy(r => r.FieldName).ToArray(),
        };

        return Result<ProjectFieldApplySummary>.Success(summary);
    }

    // ---- Field resolution ----

    private sealed record FieldDefinition(
        string FieldId,
        string DataType,
        IReadOnlyDictionary<string, string> Options);

    // Returns null when any candidate lacks an embedded FieldNodeId, triggering API fallback.
    private static Dictionary<string, FieldDefinition>? TryBuildFieldDefsFromEmbedded(
        IEnumerable<ProjectFieldDriftAction> candidates)
    {
        var lookup = new Dictionary<string, FieldDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in candidates)
        {
            if (string.IsNullOrWhiteSpace(action.FieldNodeId))
                return null;

            if (!lookup.ContainsKey(action.FieldName))
            {
                var dataType = action.OptionNodeIds.Count > 0 ? "SINGLE_SELECT" : "TEXT";
                lookup[action.FieldName] = new FieldDefinition(action.FieldNodeId, dataType, action.OptionNodeIds);
            }
        }
        return lookup;
    }

    private async Task<Result<Dictionary<string, FieldDefinition>>> ResolveFieldDefinitionsAsync(
        string projectNodeId, CancellationToken cancellationToken)
    {
        var result = await _graphQlClient.QueryAsync(
            "ProjectFieldsWithOptions",
            GraphQlQueries.ProjectFieldsWithOptions,
            new { projectId = projectNodeId },
            cancellationToken).ConfigureAwait(false);

        if (result.IsFailure)
            return Result<Dictionary<string, FieldDefinition>>.Failure(result.Errors);

        if (result.Value!.HasErrors)
            return Result<Dictionary<string, FieldDefinition>>.Failure(
                result.Value.Errors.Select(e => e.Message));

        var lookup = new Dictionary<string, FieldDefinition>(StringComparer.OrdinalIgnoreCase);

        if (!result.Value.Data.TryGetProperty("node", out var nodeEl)
            || nodeEl.ValueKind != JsonValueKind.Object)
            return Result<Dictionary<string, FieldDefinition>>.Failure(
                "Project node not found. Verify the project node ID.");

        if (!nodeEl.TryGetProperty("fields", out var fieldsEl))
            return Result<Dictionary<string, FieldDefinition>>.Failure(
                "No fields returned from project. Verify the project has configured fields.");

        foreach (var fieldNode in fieldsEl.GetProperty("nodes").EnumerateArray())
        {
            var id   = fieldNode.TryGetProperty("id",       out var idEl)   ? idEl.GetString()       : null;
            var name = fieldNode.TryGetProperty("name",     out var nameEl) ? nameEl.GetString()     : null;
            var type = fieldNode.TryGetProperty("dataType", out var dtEl)   ? dtEl.GetString()       : null;

            if (id is null || name is null || type is null)
                continue;

            var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (fieldNode.TryGetProperty("options", out var optionsEl))
            {
                foreach (var opt in optionsEl.EnumerateArray())
                {
                    var optId   = opt.TryGetProperty("id",   out var oidEl)  ? oidEl.GetString()  : null;
                    var optName = opt.TryGetProperty("name", out var onEl)   ? onEl.GetString()   : null;
                    if (optId is not null && optName is not null)
                        options[optName] = optId;
                }
            }

            lookup[name] = new FieldDefinition(id, type, options);
        }

        return Result<Dictionary<string, FieldDefinition>>.Success(lookup);
    }

    // ---- Mutation ----

    private async Task<Result> MutateFieldAsync(
        string projectId, string itemId, string fieldId,
        string dataType, string value, string? optionId,
        CancellationToken cancellationToken)
    {
        object? fieldValue = dataType.ToUpperInvariant() switch
        {
            "SINGLE_SELECT" when optionId is not null => new { singleSelectOptionId = optionId },
            "TEXT"  => new { text = value },
            "NUMBER" when double.TryParse(value, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var num) => new { number = num },
            _ => null,
        };

        if (fieldValue is null)
            return Result.Failure($"Cannot build field value for type '{dataType}' with value '{value}'.");

        var mutation = await _graphQlClient.MutateAsync(
            "UpdateProjectFieldValue",
            GraphQlMutations.UpdateProjectFieldValue,
            new { projectId, itemId, fieldId, value = fieldValue },
            cancellationToken).ConfigureAwait(false);

        if (mutation.IsFailure)
            return mutation;

        if (mutation.Value!.HasErrors)
            return Result.Failure(mutation.Value.Errors.Select(e => e.Message));

        return Result.Success();
    }
}
