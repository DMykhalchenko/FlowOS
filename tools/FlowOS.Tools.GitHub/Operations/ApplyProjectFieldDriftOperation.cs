using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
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
    public int Failed { get; init; }
    public IReadOnlyList<ProjectFieldApplyResult> Results { get; init; } = Array.Empty<ProjectFieldApplyResult>();
}

public sealed class ApplyProjectFieldDriftOperation
{
    private readonly IGitHubProjectService _projectService;

    public ApplyProjectFieldDriftOperation(IGitHubProjectService projectService)
    {
        _projectService = projectService;
    }

    public async Task<Result<ProjectFieldApplySummary>> ExecuteAsync(
        ApplyProjectFieldDriftCommand command, CancellationToken cancellationToken)
    {
        var results = new List<ProjectFieldApplyResult>();

        var candidates = command.Plan.Actions
            .Where(a => a.Classification == ProjectFieldActionClassification.SafeToApply
                     && PlanProjectFieldDriftOperation.Phase2AAllowList.Contains(a.FieldName)
                     && !string.IsNullOrWhiteSpace(a.ExpectedValue))
            .ToArray();

        foreach (var action in candidates)
        {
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

            if (string.IsNullOrWhiteSpace(action.ProjectItemId))
            {
                results.Add(new ProjectFieldApplyResult
                {
                    IssueNumber = action.IssueNumber,
                    FieldName = action.FieldName,
                    Value = action.ExpectedValue,
                    Status = "Skipped",
                    Reason = "Project item ID missing from plan. Re-run detect to refresh.",
                });
                continue;
            }

            var applyResult = await _projectService
                .SetProjectFieldValueAsync(action.ProjectItemId, action.FieldName, action.ExpectedValue!, cancellationToken)
                .ConfigureAwait(false);

            if (applyResult.IsSuccess)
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
                    Reason = string.Join("; ", applyResult.Errors),
                });
            }
        }

        // Actions filtered out entirely (not SafeToApply or not Phase 2A) are implicitly skipped.
        var skippedByPolicy = command.Plan.Actions
            .Where(a => !(a.Classification == ProjectFieldActionClassification.SafeToApply
                       && PlanProjectFieldDriftOperation.Phase2AAllowList.Contains(a.FieldName)))
            .Select(a => new ProjectFieldApplyResult
            {
                IssueNumber = a.IssueNumber,
                FieldName = a.FieldName,
                Value = a.ExpectedValue,
                Status = "Skipped",
                Reason = $"Classification: {a.Classification}. {a.ClassificationReason}",
            });

        results.AddRange(skippedByPolicy);

        var summary = new ProjectFieldApplySummary
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            DryRun = !command.Confirm,
            Applied = results.Count(r => r.Status == "Applied"),
            Skipped = results.Count(r => r.Status is "Skipped" or "DryRun"),
            Failed = results.Count(r => r.Status == "Failed"),
            Results = results.OrderBy(r => r.IssueNumber).ThenBy(r => r.FieldName).ToArray(),
        };

        return Result<ProjectFieldApplySummary>.Success(summary);
    }
}
