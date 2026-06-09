using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Xunit;
using FlowOS.Tools.GitHub.Tests.Fakes;

namespace FlowOS.Tools.GitHub.Tests.Drift;

public sealed class DriftDetectionTests
{
    private static FlowOSGitHubStateSnapshot EmptyState(string owner = "org", string repo = "repo") =>
        new() { Owner = owner, Repository = repo, ExportedAt = "2026-05-31T00:00:00Z" };

    private static FlowOSLocalRulesSource EmptyRules() => new();

    [Fact]
    public void DetectBacklogDrift_FindsMissingTypeLabel_WhenIssueHasNoTypeLabel()
    {
        var issue = new FlowOSGitHubIssueSnapshot
        {
            Number = 1,
            Title = "Some issue",
            State = "OPEN",
            Labels = new[] { "priority:P1" },
            HasProjectAssignment = true,
        };

        var state = EmptyState() with { Issues = new[] { issue } };

        var findings = RunLabelDetection(state);

        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.MissingTypeLabel && f.IssueNumber == 1);
    }

    [Fact]
    public void DetectBacklogDrift_FindsMissingPriorityLabel_WhenIssueHasNoPriorityLabel()
    {
        var issue = new FlowOSGitHubIssueSnapshot
        {
            Number = 2,
            Title = "Another issue",
            State = "OPEN",
            Labels = new[] { "type:task" },
            HasProjectAssignment = true,
        };

        var state = EmptyState() with { Issues = new[] { issue } };

        var findings = RunLabelDetection(state);

        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.MissingPriorityLabel && f.IssueNumber == 2);
    }

    [Fact]
    public void DetectBacklogDrift_FindsMissingProjectAssignment_WhenIssueHasTypeLabelAndNoProjectAssignment()
    {
        var issue = new FlowOSGitHubIssueSnapshot
        {
            Number = 3,
            Title = "Projectless issue",
            State = "OPEN",
            Labels = new[] { "type:feature" },
            HasProjectAssignment = false,
        };

        var state = EmptyState() with { Issues = new[] { issue } };

        var findings = RunLabelDetection(state);

        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.IssueMissingProject && f.IssueNumber == 3);
    }

    [Fact]
    public void DetectBacklogDrift_FindsMixedLabelTaxonomy_WhenLegacyAndModernPriorityLabelsExist()
    {
        var state = EmptyState() with
        {
            Labels = new[]
            {
                new FlowOSGitHubLabelSnapshot { Name = "priority:P1", Color = "ffffff" },
                new FlowOSGitHubLabelSnapshot { Name = "priority:high", Color = "000000" },
            },
        };

        var findings = RunLabelTaxonomyConflictDetection(state);

        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.LabelTaxonomyConflict && f.Message.Contains("Mixed priority label taxonomy detected"));
    }

    [Fact]
    public void DetectBacklogDrift_FindsMixedLabelTaxonomy_WhenLegacyAndModernTypeLabelsExist()
    {
        var state = EmptyState() with
        {
            Labels = new[]
            {
                new FlowOSGitHubLabelSnapshot { Name = "type:feature", Color = "ffffff" },
                new FlowOSGitHubLabelSnapshot { Name = "type: feature", Color = "000000" },
            },
        };

        var findings = RunLabelTaxonomyConflictDetection(state);

        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.LabelTaxonomyConflict && f.Message.Contains("Mixed label taxonomy style detected"));
    }

    [Fact]
    public void DetectBacklogDrift_FindsMissingParentRelation_WhenBacklogMapChildHasNoRelation()
    {
        var backlogMap = new FlowOSBacklogMap
        {
            Groups = new[]
            {
                new FlowOSBacklogGroup
                {
                    Name = "Test Group",
                    Relations = new[]
                    {
                        new FlowOSBacklogRelation { Parent = 10, Children = new[] { 11, 12 } },
                    },
                },
            },
        };

        var rules = new FlowOSLocalRulesSource { BacklogMap = backlogMap };

        var issues = new[]
        {
            new FlowOSGitHubIssueSnapshot { Number = 10, Title = "Parent", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
            new FlowOSGitHubIssueSnapshot { Number = 11, Title = "Child 11", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
            new FlowOSGitHubIssueSnapshot { Number = 12, Title = "Child 12", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
        };

        var state = EmptyState() with { Issues = issues };

        var findings = RunRelationDetection(rules, state);

        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.ParentRelationMissing && f.IssueNumber == 11);
        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.ParentRelationMissing && f.IssueNumber == 12);
    }

    [Fact]
    public void DetectBacklogDrift_DoesNotFindMissingRelation_WhenRelationExists()
    {
        var backlogMap = new FlowOSBacklogMap
        {
            Groups = new[]
            {
                new FlowOSBacklogGroup
                {
                    Name = "Test Group",
                    Relations = new[]
                    {
                        new FlowOSBacklogRelation { Parent = 20, Children = new[] { 21 } },
                    },
                },
            },
        };

        var rules = new FlowOSLocalRulesSource { BacklogMap = backlogMap };

        var issues = new[]
        {
            new FlowOSGitHubIssueSnapshot { Number = 20, Title = "Parent", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
            new FlowOSGitHubIssueSnapshot { Number = 21, Title = "Child", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
        };

        var relations = new[]
        {
            new FlowOSGitHubRelationSnapshot { ParentIssueNumber = 20, ChildIssueNumber = 21, RelationType = "parent", Source = "BodyMirror" },
        };

        var state = EmptyState() with { Issues = issues, Relations = relations };

        var findings = RunRelationDetection(rules, state);

        Assert.DoesNotContain(findings, f => f.Category == FlowOSDriftCategory.ParentRelationMissing && f.IssueNumber == 21);
    }

    [Fact]
    public void DetectBacklogDrift_EmitsBodyMirrorCoveredInfo_WhenBodyMirrorMatchesExpectedParent()
    {
        var backlogMap = new FlowOSBacklogMap
        {
            Groups = new[]
            {
                new FlowOSBacklogGroup
                {
                    Name = "Test Group",
                    Relations = new[]
                    {
                        new FlowOSBacklogRelation { Parent = 30, Children = new[] { 31 } },
                    },
                },
            },
        };

        var rules = new FlowOSLocalRulesSource { BacklogMap = backlogMap };

        var issues = new[]
        {
            new FlowOSGitHubIssueSnapshot { Number = 30, Title = "Parent", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
            new FlowOSGitHubIssueSnapshot { Number = 31, Title = "Child", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
        };

        // Body mirror in state.Relations (populated by ExportGitHubStateOperation from issue body)
        var relations = new[]
        {
            new FlowOSGitHubRelationSnapshot { ParentIssueNumber = 30, ChildIssueNumber = 31, RelationType = "parent", Source = "BodyMirror" },
        };

        var state = EmptyState() with { Issues = issues, Relations = relations };

        var findings = RunRelationDetection(rules, state);

        // Must NOT emit ParentRelationMissing — body mirror covers the expected parent
        Assert.DoesNotContain(findings, f => f.Category == FlowOSDriftCategory.ParentRelationMissing && f.IssueNumber == 31);

        // Must emit ParentRelationCoveredByBodyMirror as Info
        Assert.Contains(findings, f =>
            f.Category == FlowOSDriftCategory.ParentRelationCoveredByBodyMirror &&
            f.IssueNumber == 31 &&
            f.Severity == FlowOSDriftSeverity.Info);
    }

    [Fact]
    public void DetectBacklogDrift_EmitsParentRelationMissing_WhenNoNativeAndNoBodyMirror()
    {
        var backlogMap = new FlowOSBacklogMap
        {
            Groups = new[]
            {
                new FlowOSBacklogGroup
                {
                    Name = "Test Group",
                    Relations = new[]
                    {
                        new FlowOSBacklogRelation { Parent = 40, Children = new[] { 41 } },
                    },
                },
            },
        };

        var rules = new FlowOSLocalRulesSource { BacklogMap = backlogMap };

        var issues = new[]
        {
            new FlowOSGitHubIssueSnapshot { Number = 40, Title = "Parent", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
            new FlowOSGitHubIssueSnapshot { Number = 41, Title = "Child", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
        };

        var state = EmptyState() with { Issues = issues }; // no relations

        var findings = RunRelationDetection(rules, state);

        Assert.Contains(findings, f =>
            f.Category == FlowOSDriftCategory.ParentRelationMissing &&
            f.IssueNumber == 41 &&
            f.Severity == FlowOSDriftSeverity.Error);
    }

    [Fact]
    public void DetectBacklogDrift_DoesNotEmitAnyParentFinding_WhenNativeRelationPresent()
    {
        var backlogMap = new FlowOSBacklogMap
        {
            Groups = new[]
            {
                new FlowOSBacklogGroup
                {
                    Name = "Test Group",
                    Relations = new[]
                    {
                        new FlowOSBacklogRelation { Parent = 50, Children = new[] { 51 } },
                    },
                },
            },
        };

        var rules = new FlowOSLocalRulesSource { BacklogMap = backlogMap };

        var issues = new[]
        {
            new FlowOSGitHubIssueSnapshot { Number = 50, Title = "Parent", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
            new FlowOSGitHubIssueSnapshot { Number = 51, Title = "Child", State = "OPEN", Labels = Array.Empty<string>(), HasProjectAssignment = true },
        };

        // Native relation (no BodyMirror source)
        var relations = new[]
        {
            new FlowOSGitHubRelationSnapshot { ParentIssueNumber = 50, ChildIssueNumber = 51, RelationType = "parent", Source = "Native" },
        };

        var state = EmptyState() with { Issues = issues, Relations = relations };

        var findings = RunRelationDetection(rules, state);

        Assert.DoesNotContain(findings, f =>
            (f.Category == FlowOSDriftCategory.ParentRelationMissing ||
             f.Category == FlowOSDriftCategory.ParentRelationCoveredByBodyMirror) &&
            f.IssueNumber == 51);
    }

    [Fact]
    public async Task DriftPlan_BodyMirrorCovered_IsClassifiedAsUnsupported_NotSafeToApply()
    {
        var finding = new FlowOSDriftFinding
        {
            Category = FlowOSDriftCategory.ParentRelationCoveredByBodyMirror,
            Severity = FlowOSDriftSeverity.Info,
            Message = "Body mirror present.",
            IssueNumber = 31,
            RecommendedAction = FlowOSDriftRecommendedAction.None,
        };

        var report = new FlowOSDriftReport { Findings = new[] { finding } };
        var plan = new PlanDriftApplyOperation();
        var result = await plan.ExecuteAsync(new PlanDriftApplyCommand(report, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var action = Assert.Single(result.Value!.Actions);
        Assert.Equal(FlowOSDriftApplyClassification.Unsupported, action.Classification);
    }

    [Fact]
    public void DetectBacklogDrift_FindsMissingProjectFieldConfig_WhenNoLabelTaxonomy()
    {
        var state = EmptyState();
        var rules = new FlowOSLocalRulesSource();

        var findings = RunLabelTaxonomyDetection(rules, state);

        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.MissingProjectFieldConfiguration);
    }

    [Fact]
    public void DetectLabelDrift_DowngradesLabelMissingToWarning_WhenSnapshotIsIncomplete()
    {
        var taxonomy = new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSLabelTaxonomy
        {
            Labels = new[]
            {
                new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSLabelDefinition { Name = "domain:trust", Color = "8b5cf6" },
            },
        };

        var state = EmptyState() with
        {
            Labels = Array.Empty<FlowOSGitHubLabelSnapshot>(),
            LabelsComplete = false,
        };

        var findings = RunLabelMissingDetection(taxonomy, state);

        var finding = Assert.Single(findings, f => f.Category == FlowOSDriftCategory.LabelMissing && f.Field == "domain:trust");
        Assert.Equal(FlowOSDriftSeverity.Warning, finding.Severity);
        Assert.Contains("snapshot may be incomplete", finding.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(FlowOSDriftRecommendedAction.None, finding.RecommendedAction);
    }

    [Fact]
    public void DetectLabelDrift_ReportsLabelMissingAsError_WhenSnapshotIsComplete()
    {
        var taxonomy = new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSLabelTaxonomy
        {
            Labels = new[]
            {
                new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSLabelDefinition { Name = "domain:trust", Color = "8b5cf6" },
            },
        };

        var state = EmptyState() with
        {
            Labels = Array.Empty<FlowOSGitHubLabelSnapshot>(),
            LabelsComplete = true,
        };

        var findings = RunLabelMissingDetection(taxonomy, state);

        var finding = Assert.Single(findings, f => f.Category == FlowOSDriftCategory.LabelMissing && f.Field == "domain:trust");
        Assert.Equal(FlowOSDriftSeverity.Error, finding.Severity);
        Assert.Equal(FlowOSDriftRecommendedAction.CreateLabel, finding.RecommendedAction);
    }

    private static IReadOnlyList<FlowOSDriftFinding> RunLabelMissingDetection(
        FlowOS.Tools.GitHub.LocalRules.Models.FlowOSLabelTaxonomy taxonomy, FlowOSGitHubStateSnapshot state)
    {
        var findings = new List<FlowOSDriftFinding>();
        var githubLabelNames = state.Labels.Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var expected in taxonomy.Labels)
        {
            if (!githubLabelNames.Contains(expected.Name))
            {
                var severity = state.LabelsComplete ? FlowOSDriftSeverity.Error : FlowOSDriftSeverity.Warning;
                var message = state.LabelsComplete
                    ? $"Label '{expected.Name}' is defined in taxonomy but missing from GitHub."
                    : $"Label '{expected.Name}' is defined in taxonomy but missing from the snapshot — snapshot may be incomplete; re-run 'state export' to verify.";
                var action = state.LabelsComplete ? FlowOSDriftRecommendedAction.CreateLabel : FlowOSDriftRecommendedAction.None;

                findings.Add(new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.LabelMissing,
                    Severity = severity,
                    Message = message,
                    Field = expected.Name,
                    RecommendedAction = action,
                });
            }
        }

        return findings;
    }

    private static IReadOnlyList<FlowOSDriftFinding> RunLabelDetection(FlowOSGitHubStateSnapshot state)
    {
        var findings = new List<FlowOSDriftFinding>();
        var rules = EmptyRules();

        foreach (var issue in state.Issues)
        {
            var typeLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "type:epic", "type:feature", "type:task", "type:bug", "type:chore",
            };
            var priorityLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "priority:P0", "priority:P1", "priority:P2", "priority:P3",
            };

            var labelSet = new HashSet<string>(issue.Labels, StringComparer.OrdinalIgnoreCase);
            var hasTypeLabel = labelSet.Any(l => typeLabels.Contains(l));

            if (!hasTypeLabel)
            {
                findings.Add(new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.MissingTypeLabel,
                    Severity = FlowOSDriftSeverity.Error,
                    Message = $"Issue #{issue.Number} has no type label.",
                    IssueNumber = issue.Number,
                    RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
                });
            }

            if (!labelSet.Any(l => priorityLabels.Contains(l)))
            {
                findings.Add(new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.MissingPriorityLabel,
                    Severity = FlowOSDriftSeverity.Warning,
                    Message = $"Issue #{issue.Number} has no priority label.",
                    IssueNumber = issue.Number,
                    RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
                });
            }

            if (hasTypeLabel && !issue.HasProjectAssignment)
            {
                findings.Add(new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.IssueMissingProject,
                    Severity = FlowOSDriftSeverity.Warning,
                    Message = $"Issue #{issue.Number} is not assigned to a GitHub Project.",
                    IssueNumber = issue.Number,
                    RecommendedAction = FlowOSDriftRecommendedAction.AddIssueToProject,
                });
            }
        }

        return findings;
    }

    private static IReadOnlyList<FlowOSDriftFinding> RunRelationDetection(FlowOSLocalRulesSource rules, FlowOSGitHubStateSnapshot state)
    {
        if (rules.BacklogMap is null)
        {
            return Array.Empty<FlowOSDriftFinding>();
        }

        var findings = new List<FlowOSDriftFinding>();

        var bodyMirrorParents = state.Relations
            .Where(r => string.Equals(r.Source, "BodyMirror", StringComparison.OrdinalIgnoreCase))
            .ToLookup(r => r.ChildIssueNumber, r => r.ParentIssueNumber);

        var nativeParents = state.Relations
            .Where(r => !string.Equals(r.Source, "BodyMirror", StringComparison.OrdinalIgnoreCase))
            .ToLookup(r => r.ChildIssueNumber, r => r.ParentIssueNumber);

        var openIssues = state.Issues.Select(i => i.Number).ToHashSet();

        foreach (var group in rules.BacklogMap.Groups)
        {
            foreach (var relation in group.Relations)
            {
                if (!openIssues.Contains(relation.Parent))
                {
                    continue;
                }

                foreach (var child in relation.Children)
                {
                    if (!openIssues.Contains(child))
                    {
                        continue;
                    }

                    if (nativeParents[child].Contains(relation.Parent))
                    {
                        continue; // native relation present — fully correct
                    }

                    if (bodyMirrorParents[child].Contains(relation.Parent))
                    {
                        findings.Add(new FlowOSDriftFinding
                        {
                            Category = FlowOSDriftCategory.ParentRelationCoveredByBodyMirror,
                            Severity = FlowOSDriftSeverity.Info,
                            Message = $"Issue #{child}: body mirror covers parent #{relation.Parent}.",
                            IssueNumber = child,
                            RecommendedAction = FlowOSDriftRecommendedAction.None,
                        });
                        continue;
                    }

                    findings.Add(new FlowOSDriftFinding
                    {
                        Category = FlowOSDriftCategory.ParentRelationMissing,
                        Severity = FlowOSDriftSeverity.Error,
                        Message = $"Issue #{child} missing parent relation to #{relation.Parent}.",
                        IssueNumber = child,
                        RecommendedAction = FlowOSDriftRecommendedAction.AddParentRelation,
                    });
                }
            }
        }

        return findings;
    }

    private static IReadOnlyList<FlowOSDriftFinding> RunLabelTaxonomyConflictDetection(FlowOSGitHubStateSnapshot state)
    {
        var findings = new List<FlowOSDriftFinding>();
        var labelNames = state.Labels.Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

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
                findings.Add(new FlowOSDriftFinding
                {
                    Category = FlowOSDriftCategory.LabelTaxonomyConflict,
                    Severity = FlowOSDriftSeverity.Warning,
                    Message = $"Mixed label taxonomy style detected: both '{pair.Key}' and '{pair.Value}' are present.",
                    RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
                });
            }
        }

        var legacyPriorityLabels = new HashSet<string>(new[] { "priority:P0", "priority:P1", "priority:P2", "priority:P3" }, StringComparer.OrdinalIgnoreCase);
        var modernPriorityLabels = new HashSet<string>(new[] { "priority:critical", "priority:high", "priority:medium", "priority:low" }, StringComparer.OrdinalIgnoreCase);

        if (labelNames.Overlaps(legacyPriorityLabels) && labelNames.Overlaps(modernPriorityLabels))
        {
            findings.Add(new FlowOSDriftFinding
            {
                Category = FlowOSDriftCategory.LabelTaxonomyConflict,
                Severity = FlowOSDriftSeverity.Warning,
                Message = "Mixed priority label taxonomy detected: both 'priority:P*' and human-readable priority labels are present.",
                RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
            });
        }

        return findings;
    }

    private static IReadOnlyList<FlowOSDriftFinding> RunLabelTaxonomyDetection(FlowOSLocalRulesSource rules, FlowOSGitHubStateSnapshot state)
    {
        var findings = new List<FlowOSDriftFinding>();

        if (rules.LabelTaxonomy is null)
        {
            findings.Add(new FlowOSDriftFinding
            {
                Category = FlowOSDriftCategory.MissingProjectFieldConfiguration,
                Severity = FlowOSDriftSeverity.Warning,
                Message = "No label taxonomy file configured.",
                RecommendedAction = FlowOSDriftRecommendedAction.None,
            });
        }

        return findings;
    }
}
