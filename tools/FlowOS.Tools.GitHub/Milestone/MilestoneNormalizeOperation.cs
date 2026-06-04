using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Defaults;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Milestone;

public sealed record MilestoneNormalizeParams(
    GitHubRepositoryRef Repository,
    string? MilestoneRoadmapPath,
    string OutputDir,
    bool Apply,
    bool Confirm
);

public sealed class MilestoneNormalizeOperation
{
    private readonly IGitHubRestClient _restClient;
    private readonly IFlowOSMilestoneRoadmapReader _roadmapReader;

    public MilestoneNormalizeOperation(IGitHubRestClient restClient, IFlowOSMilestoneRoadmapReader roadmapReader)
    {
        _restClient = restClient;
        _roadmapReader = roadmapReader;
    }

    public async Task<Result<MilestoneNormalizeReport>> ExecuteAsync(MilestoneNormalizeParams p, CancellationToken cancellationToken)
    {
        FlowOSMilestoneRoadmap roadmap;
        if (p.MilestoneRoadmapPath is not null && File.Exists(p.MilestoneRoadmapPath))
        {
            var roadmapResult = await _roadmapReader.ReadAsync(p.MilestoneRoadmapPath, cancellationToken).ConfigureAwait(false);
            if (roadmapResult.IsFailure)
            {
                return Result<MilestoneNormalizeReport>.Failure(roadmapResult.Errors);
            }

            roadmap = roadmapResult.Value!;
        }
        else
        {
            roadmap = FlowOSMilestoneDefaults.Build();
        }

        var githubResult = await _restClient.ListMilestonesRestAsync(p.Repository, cancellationToken).ConfigureAwait(false);
        if (githubResult.IsFailure)
        {
            return Result<MilestoneNormalizeReport>.Failure(githubResult.Errors);
        }

        var githubMilestones = githubResult.Value!;
        var configuredMilestones = roadmap.Milestones;

        var actions = ClassifyActions(configuredMilestones, githubMilestones);
        var dryRun = !(p.Apply && p.Confirm);

        if (!dryRun)
        {
            var applyErrors = await ApplyActionsAsync(p.Repository, actions, configuredMilestones, githubMilestones, cancellationToken).ConfigureAwait(false);
            if (applyErrors.Count > 0)
            {
                return Result<MilestoneNormalizeReport>.Failure(applyErrors);
            }
        }

        return Result<MilestoneNormalizeReport>.Success(new MilestoneNormalizeReport(
            DateTimeOffset.UtcNow,
            p.Repository.FullName,
            dryRun,
            actions
        ));
    }

    internal static IReadOnlyList<MilestoneNormalizationAction> ClassifyActions(
        IReadOnlyList<FlowOSMilestoneDefinition> configured,
        IReadOnlyList<GitHubRestMilestoneInfo> github)
    {
        var actions = new List<MilestoneNormalizationAction>();

        foreach (var def in configured)
        {
            var exact = github.FirstOrDefault(g => string.Equals(g.Title, def.Title, StringComparison.OrdinalIgnoreCase));
            if (exact is null)
            {
                var partial = github.Where(g => g.Title.Contains(def.Title, StringComparison.OrdinalIgnoreCase) ||
                                                def.Title.Contains(g.Title, StringComparison.OrdinalIgnoreCase)).ToArray();

                if (partial.Length > 0)
                {
                    actions.Add(new MilestoneNormalizationAction(
                        def.Title,
                        MilestoneNormalizationClassification.ManualOnly,
                        MilestoneNormalizationActionType.Ambiguous,
                        $"No exact match; {partial.Length} partial match(es) found: {string.Join(", ", partial.Select(p => $"'{p.Title}'"))}. Manual rename required."
                    ));
                }
                else
                {
                    var fullyDefined = !string.IsNullOrWhiteSpace(def.Title) && !string.IsNullOrWhiteSpace(def.Description);
                    actions.Add(new MilestoneNormalizationAction(
                        def.Title,
                        fullyDefined ? MilestoneNormalizationClassification.SafeToApply : MilestoneNormalizationClassification.RequiresConfirmation,
                        MilestoneNormalizationActionType.Missing,
                        fullyDefined
                            ? "Milestone is fully defined in config and absent from GitHub — safe to create."
                            : "Milestone is missing description in config — confirm before creating."
                    ));
                }
            }
            else
            {
                var mismatches = new List<string>();

                if (!string.IsNullOrWhiteSpace(def.Description) &&
                    !string.Equals(exact.Description?.Trim(), def.Description.Trim(), StringComparison.Ordinal))
                {
                    mismatches.Add($"description differs (GitHub: '{exact.Description}', config: '{def.Description}')");
                }

                if (!string.IsNullOrWhiteSpace(def.DueDate) && exact.DueOn.HasValue)
                {
                    if (!DateTimeOffset.TryParse(def.DueDate, out var configDue) ||
                        !DateOnly.FromDateTime(exact.DueOn.Value.UtcDateTime).Equals(DateOnly.FromDateTime(configDue.UtcDateTime)))
                    {
                        mismatches.Add($"due date differs (GitHub: '{exact.DueOn:yyyy-MM-dd}', config: '{def.DueDate}')");
                    }
                }
                else if (!string.IsNullOrWhiteSpace(def.DueDate) && !exact.DueOn.HasValue)
                {
                    mismatches.Add($"due date missing in GitHub (config: '{def.DueDate}')");
                }

                if (mismatches.Count > 0)
                {
                    actions.Add(new MilestoneNormalizationAction(
                        def.Title,
                        MilestoneNormalizationClassification.RequiresConfirmation,
                        MilestoneNormalizationActionType.Mismatch,
                        $"Milestone exists but has mismatches: {string.Join("; ", mismatches)}.",
                        exact.Number
                    ));
                }
            }
        }

        var configTitles = configured.Select(c => c.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var gh in github.Where(g => !configTitles.Contains(g.Title)))
        {
            actions.Add(new MilestoneNormalizationAction(
                gh.Title,
                MilestoneNormalizationClassification.Info,
                MilestoneNormalizationActionType.UnknownGitHub,
                "Milestone exists in GitHub but is not in local config — no action taken.",
                gh.Number
            ));
        }

        return actions;
    }

    private async Task<IReadOnlyList<string>> ApplyActionsAsync(
        GitHubRepositoryRef repository,
        IReadOnlyList<MilestoneNormalizationAction> actions,
        IReadOnlyList<FlowOSMilestoneDefinition> configured,
        IReadOnlyList<GitHubRestMilestoneInfo> github,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        foreach (var action in actions)
        {
            if (action.Classification == MilestoneNormalizationClassification.SafeToApply &&
                action.ActionType == MilestoneNormalizationActionType.Missing)
            {
                var def = configured.First(c => string.Equals(c.Title, action.Title, StringComparison.OrdinalIgnoreCase));
                var result = await _restClient.CreateMilestoneAsync(repository, def.Title, def.Description, def.DueDate, cancellationToken).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    errors.AddRange(result.Errors.Select(e => $"Failed to create milestone '{def.Title}': {e}"));
                }
            }
            else if (action.Classification == MilestoneNormalizationClassification.RequiresConfirmation &&
                     action.ActionType == MilestoneNormalizationActionType.Mismatch &&
                     action.GitHubNumber.HasValue)
            {
                var def = configured.FirstOrDefault(c => string.Equals(c.Title, action.Title, StringComparison.OrdinalIgnoreCase));
                if (def is not null)
                {
                    var result = await _restClient.UpdateMilestoneAsync(repository, action.GitHubNumber.Value, def.Description, def.DueDate, null, cancellationToken).ConfigureAwait(false);
                    if (result.IsFailure)
                    {
                        errors.AddRange(result.Errors.Select(e => $"Failed to update milestone '{def.Title}': {e}"));
                    }
                }
            }
        }

        return errors;
    }
}
