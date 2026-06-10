using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Process;

public sealed class ProcessAuditOperationTests
{
    private static readonly GitHubRepositoryRef DefaultRepo = new("org", "repo");

    private static string EmptyOpenIssuesJson => """
        {
          "repository": {
            "issues": {
              "pageInfo": { "hasNextPage": false, "endCursor": null },
              "nodes": []
            }
          }
        }
        """;

    private static string EmptyLabelsJson  => """{"repository":{"labels":{"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[]}}}""";
    private static string EmptyMilestonesJson => """{"repository":{"milestones":{"nodes":[]}}}""";

    private static string MinimalBacklogMap => """
        {
          "Generated": "2026-06-01",
          "Repository": "org/repo",
          "Groups": [],
          "OpenDecisions": []
        }
        """;

    [Fact]
    public async Task Execute_ReturnsSuccessReport_WhenProjectTitleAbsent()
    {
        var graphQl = BuildBacklogGqlClient();
        var mapFile = WriteTempFile(MinimalBacklogMap);
        var prFile  = WriteTempFile("## Summary\n");
        var tmplDir = CreateTempDir();
        try
        {
            var op = BuildOperation(graphQl);
            var result = await op.ExecuteAsync(
                new ProcessAuditParams(
                    DefaultRepo,
                    new LocalRulesReaderOptions
                    {
                        IssueTemplatesDirectory = tmplDir,
                        PullRequestTemplatePath = prFile,
                        BacklogMapPath = mapFile,
                    },
                    ProjectTitle: null,
                    ProjectFieldMapPath: "scripts/github/project-fields.flowos.json",
                    OutputDirectory: ".tmp/test/process-audit"),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            var report = result.Value!;
            Assert.NotNull(report.BacklogReport);
            Assert.Null(report.FieldDriftReport);
            Assert.Null(report.FieldPlan);
            // Warning about skipped field detection expected
            Assert.Contains(report.Warnings, w => w.Contains("project title", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            File.Delete(mapFile);
            File.Delete(prFile);
            Directory.Delete(tmplDir, recursive: true);
        }
    }

    [Fact]
    public async Task Execute_IncludesBacklogReport_AndSkipsFieldDetection_WhenProjectNotFound()
    {
        // GraphQL client returns error for project lookup but has data for backlog queries.
        var graphQl = BuildBacklogGqlClient();
        // No setup for ProjectV2ByTitle → FakeGraphQlClient returns failure for that query.

        var mapFile = WriteTempFile(MinimalBacklogMap);
        var prFile  = WriteTempFile("## Summary\n");
        var tmplDir = CreateTempDir();
        try
        {
            var op = BuildOperation(graphQl);
            var result = await op.ExecuteAsync(
                new ProcessAuditParams(
                    DefaultRepo,
                    new LocalRulesReaderOptions
                    {
                        IssueTemplatesDirectory = tmplDir,
                        PullRequestTemplatePath = prFile,
                        BacklogMapPath = mapFile,
                    },
                    ProjectTitle: "FlowOS Roadmap",
                    ProjectFieldMapPath: WriteTempFile(MinimalFieldMap),
                    OutputDirectory: ".tmp/test/process-audit"),
                CancellationToken.None);

            // Operation succeeds — field detection failure is a warning, not a hard failure.
            Assert.True(result.IsSuccess);
            var report = result.Value!;
            Assert.NotNull(report.BacklogReport);
            Assert.Null(report.FieldDriftReport);
            Assert.Contains(report.Warnings, w => w.Contains("field drift detection failed", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            File.Delete(mapFile);
            File.Delete(prFile);
            Directory.Delete(tmplDir, recursive: true);
        }
    }

    [Fact]
    public async Task Execute_ReturnsBacklogAndFieldReports_WhenProjectFound()
    {
        var graphQl = BuildBacklogGqlClient();
        graphQl.SetupQuery("ProjectV2ByTitle", ProjectJson("PVT_1", "FlowOS Roadmap"));
        graphQl.SetupQuery("ProjectItemsWithFieldValues", EmptyProjectItemsJson);

        var mapFile      = WriteTempFile(MinimalBacklogMap);
        var prFile       = WriteTempFile("## Summary\n");
        var fieldMapFile = WriteTempFile(MinimalFieldMap);
        var tmplDir      = CreateTempDir();
        try
        {
            var op = BuildOperation(graphQl);
            var result = await op.ExecuteAsync(
                new ProcessAuditParams(
                    DefaultRepo,
                    new LocalRulesReaderOptions
                    {
                        IssueTemplatesDirectory = tmplDir,
                        PullRequestTemplatePath = prFile,
                        BacklogMapPath = mapFile,
                    },
                    ProjectTitle: "FlowOS Roadmap",
                    ProjectFieldMapPath: fieldMapFile,
                    OutputDirectory: ".tmp/test/process-audit"),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            var report = result.Value!;
            Assert.NotNull(report.BacklogReport);
            Assert.NotNull(report.FieldDriftReport);
            Assert.NotNull(report.FieldPlan);
            Assert.NotEmpty(report.GeneratedAt);
        }
        finally
        {
            File.Delete(mapFile);
            File.Delete(prFile);
            File.Delete(fieldMapFile);
            Directory.Delete(tmplDir, recursive: true);
        }
    }

    [Fact]
    public void HasFindings_ReturnsTrue_WhenBacklogDriftErrorsPresent()
    {
        var report = new ProcessAuditReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            BacklogReport = new FlowOS.Tools.GitHub.Repair.Models.BacklogNormalizeReport
            {
                DriftReport = new FlowOS.Tools.GitHub.Drift.Models.FlowOSDriftReport
                {
                    GeneratedAt = DateTime.UtcNow.ToString("o"),
                    Findings = new[]
                    {
                        new FlowOS.Tools.GitHub.Drift.Models.FlowOSDriftFinding
                        {
                            Severity = FlowOS.Tools.GitHub.Drift.Models.FlowOSDriftSeverity.Error,
                            Category = FlowOS.Tools.GitHub.Drift.Models.FlowOSDriftCategory.MissingTypeLabel,
                            Message = "test error",
                            RecommendedAction = FlowOS.Tools.GitHub.Drift.Models.FlowOSDriftRecommendedAction.ManualReview,
                        },
                    },
                },
            },
        };

        Assert.True(report.HasFindings);
        Assert.Equal(1, report.BacklogDriftErrors);
    }

    [Fact]
    public void HasFindings_ReturnsFalse_WhenNoFindings()
    {
        var report = new ProcessAuditReport { GeneratedAt = DateTime.UtcNow.ToString("o") };

        Assert.False(report.HasFindings);
        Assert.Equal(0, report.BacklogDriftErrors);
        Assert.Equal(0, report.FieldMissingCount);
        Assert.Equal(0, report.FieldMismatchCount);
    }

    // ---- helpers ----

    private static FakeGraphQlClient BuildBacklogGqlClient()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("OpenIssues",   EmptyOpenIssuesJson);
        graphQl.SetupQuery("Labels",       EmptyLabelsJson);
        graphQl.SetupQuery("Milestones",   EmptyMilestonesJson);
        return graphQl;
    }

    private static ProcessAuditOperation BuildOperation(FakeGraphQlClient graphQl)
    {
        var rest            = new FakeRestClient();
        var nodeIdResolver  = new GitHubNodeIdResolver(graphQl, rest);
        var labelService    = new GitHubLabelService(graphQl, rest);
        var milestoneService = new GitHubMilestoneService(graphQl);
        var projectService  = new GitHubProjectService(graphQl, nodeIdResolver);
        var issueService    = new GitHubIssueService(graphQl, rest, nodeIdResolver, milestoneService, projectService, labelService);
        var relationService = new GitHubRelationService(issueService);

        var backlogMapReader = new FlowOSBacklogMapReader();
        var labelTaxReader   = new FlowOSLabelTaxonomyReader();
        var msReader         = new FlowOSMilestoneRoadmapReader();
        var projReader       = new FlowOSProjectFieldMapReader();
        var localRulesReader = new FlowOSLocalRulesReader(backlogMapReader, labelTaxReader, msReader, projReader);

        var stateExport  = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);
        var driftDetect  = new DetectBacklogDriftOperation(localRulesReader, stateExport);
        var driftPlan    = new PlanDriftApplyOperation();
        var repairPlan   = new RepairRelationPlanOperation(relationService, backlogMapReader);
        var backlogNorm  = new BacklogNormalizeOperation(driftDetect, driftPlan, repairPlan);

        var fieldMapReader  = new FlowOSProjectFieldMapReader();
        var fieldDetect     = new DetectProjectFieldDriftOperation(projectService, graphQl, graphQl, fieldMapReader);
        var fieldPlan       = new PlanProjectFieldDriftOperation();

        return new ProcessAuditOperation(backlogNorm, fieldDetect, fieldPlan);
    }

    private static string ProjectJson(string projectId, string title) => $$"""
        {
          "user": { "projectsV2": { "nodes": [{ "id": "{{projectId}}", "title": "{{title}}" }] } },
          "organization": { "projectsV2": { "nodes": [] } }
        }
        """;

    private static string EmptyProjectItemsJson => """
        {
          "node": {
            "items": {
              "pageInfo": { "hasNextPage": false, "endCursor": null },
              "nodes": []
            }
          }
        }
        """;

    private static string MinimalFieldMap => """
        {
          "ProjectTitle": "FlowOS Roadmap",
          "Fields": []
        }
        """;

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "flowos-audit-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string WriteTempFile(string content)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        return path;
    }
}
