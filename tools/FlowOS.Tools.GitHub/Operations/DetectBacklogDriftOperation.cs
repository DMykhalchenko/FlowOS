using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record DetectBacklogDriftCommand(
    GitHubRepositoryRef Repository,
    LocalRulesReaderOptions LocalRulesOptions,
    string? ProjectTitle,
    string? MarkdownOutputPath,
    string? JsonOutputPath);

public sealed class DetectBacklogDriftOperation
{
    private readonly IFlowOSLocalRulesReader _localRulesReader;
    private readonly ExportGitHubStateOperation _stateExport;

    public DetectBacklogDriftOperation(
        IFlowOSLocalRulesReader localRulesReader,
        ExportGitHubStateOperation stateExport)
    {
        _localRulesReader = localRulesReader;
        _stateExport = stateExport;
    }

    public async Task<Result<FlowOSDriftReport>> ExecuteAsync(DetectBacklogDriftCommand command, CancellationToken cancellationToken)
    {
        var rulesResult = await _localRulesReader.ReadAsync(command.LocalRulesOptions, cancellationToken).ConfigureAwait(false);
        if (rulesResult.IsFailure)
        {
            return Result<FlowOSDriftReport>.Failure(rulesResult.Errors);
        }

        var rules = rulesResult.Value!;

        var stateResult = await _stateExport.ExecuteAsync(
            new ExportGitHubStateCommand(command.Repository, command.ProjectTitle, string.Empty),
            cancellationToken).ConfigureAwait(false);

        if (stateResult.IsFailure)
        {
            return Result<FlowOSDriftReport>.Failure(stateResult.Errors);
        }

        var state = stateResult.Value!;
        var allWarnings = new List<string>(rules.Warnings);
        allWarnings.AddRange(state.Warnings);

        var findings = new List<FlowOSDriftFinding>();

        findings.AddRange(DetectLabelDrift(rules, state));
        findings.AddRange(DetectMilestoneDrift(rules, state));
        findings.AddRange(DetectIssueDrift(rules, state));
        findings.AddRange(DetectRelationDrift(rules, state));

        var report = new FlowOSDriftReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.Repository.Owner,
            Repository = command.Repository.Name,
            Findings = findings.OrderBy(f => f.Severity).ThenBy(f => f.IssueNumber).ToArray(),
            Warnings = allWarnings,
        };

        return Result<FlowOSDriftReport>.Success(report);
    }

    private static IEnumerable<FlowOSDriftFinding> DetectLabelDrift(
        LocalRules.Models.FlowOSLocalRulesSource rules, FlowOSGitHubStateSnapshot state)
    {
        if (rules.LabelTaxonomy is null)
        {
            yield return new FlowOSDriftFinding
            {
                Category = FlowOSDriftCategory.MissingProjectFieldConfiguration,
                Severity = FlowOSDriftSeverity.Warning,
                Message = "No label taxonomy file configured. Label drift cannot be detected.",
                RecommendedAction = FlowOSDriftRecommendedAction.None,
                Evidence = new FlowOSDriftEvidence { SourceFile = "scripts/github/label-taxonomy.flowos.json" },
            };

            yield break;
        }

        var githubLabelNames = state.Labels.Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var expected in rules.LabelTaxonomy.Labels)
        {
            if (!githubLabelNames.Contains(expected.Name))
            {
                var labelMissingSeverity = state.LabelsComplete
                    ? FlowOSDriftSeverity.Error
                    : FlowOSDriftSeverity.Warning;

                var labelMissingMessage = state.LabelsComplete
                    ? $"Label '{expected.Name}' is defined in taxonomy but missing from GitHub."
                    : $"Label '{expected.Name}' is defined in taxonomy but missing from the snapshot — snapshot may be incomplete; re-run 'state export' to verify.";

                yield return new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.LabelMissing,
                    Severity = labelMissingSeverity,
                    Message = labelMissingMessage,
                    Field = expected.Name,
                    RecommendedAction = state.LabelsComplete
                        ? FlowOSDriftRecommendedAction.CreateLabel
                        : FlowOSDriftRecommendedAction.None,
                    Evidence = new FlowOSDriftEvidence
                    {
                        ExpectedValue = expected.Name,
                        ActualValue = null,
                        SourceFile = "scripts/github/label-taxonomy.flowos.json",
                    },
                };

                continue;
            }

            var actual = state.Labels.First(l => string.Equals(l.Name, expected.Name, StringComparison.OrdinalIgnoreCase));

            if (!string.Equals(actual.Color, expected.Color, StringComparison.OrdinalIgnoreCase))
            {
                yield return new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.LabelColorMismatch,
                    Severity = FlowOSDriftSeverity.Warning,
                    Message = $"Label '{expected.Name}' color mismatch: expected '{expected.Color}', got '{actual.Color}'.",
                    Field = expected.Name,
                    RecommendedAction = FlowOSDriftRecommendedAction.UpdateLabelColor,
                    Evidence = new FlowOSDriftEvidence
                    {
                        ExpectedValue = expected.Color,
                        ActualValue = actual.Color,
                        SourceFile = "scripts/github/label-taxonomy.flowos.json",
                    },
                };
            }

            if (expected.Description is not null &&
                !string.Equals(actual.Description, expected.Description, StringComparison.Ordinal))
            {
                yield return new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.LabelDescriptionMismatch,
                    Severity = FlowOSDriftSeverity.Info,
                    Message = $"Label '{expected.Name}' description differs from taxonomy.",
                    Field = expected.Name,
                    RecommendedAction = FlowOSDriftRecommendedAction.UpdateLabelDescription,
                    Evidence = new FlowOSDriftEvidence
                    {
                        ExpectedValue = expected.Description,
                        ActualValue = actual.Description,
                        SourceFile = "scripts/github/label-taxonomy.flowos.json",
                    },
                };
            }
        }

        foreach (var finding in DetectLegacyLabelTaxonomyConflicts(state.Labels))
        {
            yield return finding;
        }
    }

    private static IEnumerable<FlowOSDriftFinding> DetectLegacyLabelTaxonomyConflicts(IReadOnlyList<FlowOSGitHubLabelSnapshot> labels)
    {
        var labelNames = labels.Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var typeLabelPairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["type:feature"] = "type: feature",
            ["type:task"] = "type: task",
            ["type:bug"] = "type: bug",
            ["type:epic"] = "type: epic",
        };

        foreach (var pair in typeLabelPairs)
        {
            if (labelNames.Contains(pair.Key) && labelNames.Contains(pair.Value))
            {
                yield return new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.LabelTaxonomyConflict,
                    Severity = FlowOSDriftSeverity.Warning,
                    Message = $"Mixed label taxonomy style detected: both '{pair.Key}' and '{pair.Value}' are present.",
                    RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
                    Evidence = new FlowOSDriftEvidence
                    {
                        ExpectedValue = pair.Key,
                        ActualValue = pair.Value,
                        SourceFile = "scripts/github/label-taxonomy.flowos.json",
                    },
                };
            }
        }

        var legacyPriorityLabels = new HashSet<string>(new[] { "priority:P0", "priority:P1", "priority:P2", "priority:P3" }, StringComparer.OrdinalIgnoreCase);
        var modernPriorityLabels = new HashSet<string>(new[] { "priority:critical", "priority:high", "priority:medium", "priority:low" }, StringComparer.OrdinalIgnoreCase);

        if (labelNames.Overlaps(legacyPriorityLabels) && labelNames.Overlaps(modernPriorityLabels))
        {
            yield return new FlowOSDriftFinding
            {
                Category = FlowOSDriftCategory.LabelTaxonomyConflict,
                Severity = FlowOSDriftSeverity.Warning,
                Message = "Mixed priority label taxonomy detected: both 'priority:P*' and human-readable priority labels are present.",
                RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
                Evidence = new FlowOSDriftEvidence
                {
                    SourceFile = "scripts/github/label-taxonomy.flowos.json",
                },
            };
        }
    }

    private static IEnumerable<FlowOSDriftFinding> DetectMilestoneDrift(
        LocalRules.Models.FlowOSLocalRulesSource rules, FlowOSGitHubStateSnapshot state)
    {
        if (rules.MilestoneRoadmap is null)
        {
            yield return new FlowOSDriftFinding
            {
                Category = FlowOSDriftCategory.MissingProjectFieldConfiguration,
                Severity = FlowOSDriftSeverity.Warning,
                Message = "No milestone roadmap file configured. Milestone drift cannot be detected.",
                RecommendedAction = FlowOSDriftRecommendedAction.None,
                Evidence = new FlowOSDriftEvidence { SourceFile = "scripts/github/milestones.flowos.json" },
            };

            yield break;
        }

        var githubMilestoneTitles = state.Milestones.Select(m => m.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var expected in rules.MilestoneRoadmap.Milestones)
        {
            if (!githubMilestoneTitles.Contains(expected.Title))
            {
                yield return new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.MilestoneMissing,
                    Severity = FlowOSDriftSeverity.Error,
                    Message = $"Milestone '{expected.Title}' is in roadmap but missing from GitHub.",
                    Field = expected.Title,
                    RecommendedAction = FlowOSDriftRecommendedAction.CreateMilestone,
                    Evidence = new FlowOSDriftEvidence
                    {
                        ExpectedValue = expected.Title,
                        ActualValue = null,
                        SourceFile = "scripts/github/milestones.flowos.json",
                    },
                };
            }
        }
    }

    private static IEnumerable<FlowOSDriftFinding> DetectIssueDrift(
        LocalRules.Models.FlowOSLocalRulesSource rules, FlowOSGitHubStateSnapshot state)
    {
        var typeLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "type:epic", "type:feature", "type:task", "type:bug", "type:chore",
        };

        var priorityLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "priority:P0", "priority:P1", "priority:P2", "priority:P3",
        };

        foreach (var issue in state.Issues)
        {
            var labelSet = new HashSet<string>(issue.Labels, StringComparer.OrdinalIgnoreCase);
            var hasTypeLabel = labelSet.Any(l => typeLabels.Contains(l));

            if (!hasTypeLabel)
            {
                yield return new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.MissingTypeLabel,
                    Severity = FlowOSDriftSeverity.Error,
                    Message = $"Issue #{issue.Number} '{issue.Title}' has no type label (type:*).",
                    IssueNumber = issue.Number,
                    RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
                };
            }

            if (!labelSet.Any(l => priorityLabels.Contains(l)))
            {
                yield return new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.MissingPriorityLabel,
                    Severity = FlowOSDriftSeverity.Warning,
                    Message = $"Issue #{issue.Number} '{issue.Title}' has no priority label (priority:*).",
                    IssueNumber = issue.Number,
                    RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
                };
            }

            if (hasTypeLabel && !issue.HasProjectAssignment)
            {
                yield return new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.IssueMissingProject,
                    Severity = FlowOSDriftSeverity.Warning,
                    Message = $"Issue #{issue.Number} '{issue.Title}' is not assigned to a GitHub Project.",
                    IssueNumber = issue.Number,
                    RecommendedAction = FlowOSDriftRecommendedAction.AddIssueToProject,
                };
            }
        }
    }

    private static IEnumerable<FlowOSDriftFinding> DetectRelationDrift(
        LocalRules.Models.FlowOSLocalRulesSource rules, FlowOSGitHubStateSnapshot state)
    {
        if (rules.BacklogMap is null)
        {
            yield break;
        }

        // Build a lookup: child → set of parent issue numbers covered by native or body-mirror evidence.
        var bodyMirrorParentsByChild = state.Relations
            .Where(r => string.Equals(r.Source, "BodyMirror", StringComparison.OrdinalIgnoreCase))
            .ToLookup(r => r.ChildIssueNumber, r => r.ParentIssueNumber);

        var nativeParentsByChild = state.Relations
            .Where(r => !string.Equals(r.Source, "BodyMirror", StringComparison.OrdinalIgnoreCase))
            .ToLookup(r => r.ChildIssueNumber, r => r.ParentIssueNumber);

        var openIssueNumbers = state.Issues.Select(i => i.Number).ToHashSet();

        foreach (var group in rules.BacklogMap.Groups)
        {
            foreach (var relation in group.Relations)
            {
                if (!openIssueNumbers.Contains(relation.Parent))
                {
                    continue;
                }

                foreach (var child in relation.Children)
                {
                    if (!openIssueNumbers.Contains(child))
                    {
                        continue;
                    }

                    var hasNative = nativeParentsByChild[child].Contains(relation.Parent);
                    if (hasNative)
                    {
                        // Native relation present — fully correct, no finding.
                        continue;
                    }

                    var hasBodyMirror = bodyMirrorParentsByChild[child].Contains(relation.Parent);
                    if (hasBodyMirror)
                    {
                        // Body mirror covers the expected parent. Not an error, but native evidence is preferred.
                        yield return new FlowOSDriftFinding
                        {
                            Category = FlowOSDriftCategory.ParentRelationCoveredByBodyMirror,
                            Severity = FlowOSDriftSeverity.Info,
                            Message = $"Issue #{child} should be a child of #{relation.Parent} per backlog-map (group: {group.Name}). Native relation was not found in the state snapshot; body-mirror relation is present and covers the expected parent.",
                            IssueNumber = child,
                            Field = $"parent:{relation.Parent}",
                            RecommendedAction = FlowOSDriftRecommendedAction.None,
                            Evidence = new FlowOSDriftEvidence
                            {
                                ExpectedValue = $"parent:{relation.Parent}",
                                ActualValue = "BodyMirror",
                                SourceFile = "scripts/github/backlog-map.flowos.json",
                            },
                        };
                        continue;
                    }

                    // No native relation and no body mirror — the relation is genuinely missing.
                    yield return new FlowOSDriftFinding
                    {
                        Category = FlowOSDriftCategory.ParentRelationMissing,
                        Severity = FlowOSDriftSeverity.Error,
                        Message = $"Issue #{child} should be a child of #{relation.Parent} per backlog-map (group: {group.Name}), but no relation or body-mirror is present.",
                        IssueNumber = child,
                        Field = $"parent:{relation.Parent}",
                        RecommendedAction = FlowOSDriftRecommendedAction.AddParentRelation,
                        Evidence = new FlowOSDriftEvidence
                        {
                            ExpectedValue = $"parent:{relation.Parent}",
                            ActualValue = null,
                            SourceFile = "scripts/github/backlog-map.flowos.json",
                        },
                    };
                }
            }
        }
    }
}
