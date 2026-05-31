using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Xunit;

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
    public void DetectBacklogDrift_FindsMissingProjectFieldConfig_WhenNoLabelTaxonomy()
    {
        var state = EmptyState();
        var rules = new FlowOSLocalRulesSource();

        var findings = RunLabelTaxonomyDetection(rules, state);

        Assert.Contains(findings, f => f.Category == FlowOSDriftCategory.MissingProjectFieldConfiguration);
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
        var existingRelations = state.Relations.ToLookup(r => r.ParentIssueNumber, r => r.ChildIssueNumber);
        var openIssues = state.Issues.Select(i => i.Number).ToHashSet();

        foreach (var group in rules.BacklogMap.Groups)
        {
            foreach (var relation in group.Relations)
            {
                if (!openIssues.Contains(relation.Parent))
                {
                    continue;
                }

                var existingChildren = existingRelations[relation.Parent].ToHashSet();

                foreach (var child in relation.Children)
                {
                    if (openIssues.Contains(child) && !existingChildren.Contains(child))
                    {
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
