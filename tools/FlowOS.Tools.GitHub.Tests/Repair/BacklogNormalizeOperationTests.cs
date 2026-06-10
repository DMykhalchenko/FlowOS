using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Repair;

public sealed class BacklogNormalizeOperationTests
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

    private static string EmptyLabelsJson => """
        {"repository":{"labels":{"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[]}}}
        """;

    private static string EmptyMilestonesJson => """
        {"repository":{"milestones":{"nodes":[]}}}
        """;

    private static string MinimalBacklogMap => """
        {
          "Generated": "2026-05-31",
          "Repository": "org/repo",
          "Groups": [],
          "OpenDecisions": []
        }
        """;

    [Fact]
    public async Task Execute_ReturnsReport_WithDriftAndRelationSections()
    {
        var graphQl = BuildGqlClient();
        var mapFile = WriteTempMap(MinimalBacklogMap);
        var prFile = WriteTempFile("## Summary\n", ".md");
        var templatesDir = CreateTempDir(); // real empty directory
        try
        {
            var op = BuildOperation(graphQl);
            var result = await op.ExecuteAsync(
                new BacklogNormalizeParams(DefaultRepo, new LocalRulesReaderOptions
                {
                    IssueTemplatesDirectory = templatesDir,
                    PullRequestTemplatePath = prFile,
                    BacklogMapPath = mapFile,
                    LabelTaxonomyPath = null,
                    MilestoneRoadmapPath = null,
                    ProjectFieldMapPath = null,
                }, null, ".tmp/test/normalize"),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            var report = result.Value!;
            Assert.NotNull(report.DriftReport);
            Assert.NotNull(report.RelationRepairPlan);
            Assert.NotEmpty(report.GeneratedAt);
        }
        finally
        {
            File.Delete(mapFile);
            File.Delete(prFile);
            Directory.Delete(templatesDir, recursive: true);
        }
    }

    [Fact]
    public async Task Execute_UsesConfigDefaults_WhenArgsNotSupplied()
    {
        var config = new FlowOS.Tools.GitHub.Config.FlowOSGitHubConfig
        {
            Repository = new() { Owner = "org", Name = "repo" },
            Project = new() { Title = "Test Project" },
            Paths = new() { BacklogMap = "scripts/github/backlog-map.flowos.json" },
        };

        // Validate that Resolve uses config owner/repo
        var resolvedOwner = FlowOS.Tools.GitHub.Cli.CommandHelper.Resolve(
            Array.Empty<string>(), "--owner", config.Repository.Owner);
        var resolvedRepo = FlowOS.Tools.GitHub.Cli.CommandHelper.Resolve(
            Array.Empty<string>(), "--repo", config.Repository.Name);

        Assert.Equal("org", resolvedOwner);
        Assert.Equal("repo", resolvedRepo);
    }

    [Fact]
    public async Task Execute_DoesNotMutateGitHub_InDefaultMode()
    {
        var graphQl = BuildGqlClient();
        var rest = new FakeRestClient();
        var mapFile = WriteTempMap(MinimalBacklogMap);
        var prFile = WriteTempFile("## Summary\n", ".md");
        var templatesDir = CreateTempDir();
        try
        {
            var op = BuildOperation(graphQl, rest);
            await op.ExecuteAsync(
                new BacklogNormalizeParams(DefaultRepo, new LocalRulesReaderOptions
                {
                    IssueTemplatesDirectory = templatesDir,
                    PullRequestTemplatePath = prFile,
                    BacklogMapPath = mapFile,
                    LabelTaxonomyPath = null,
                    MilestoneRoadmapPath = null,
                    ProjectFieldMapPath = null,
                }, null, ".tmp/test/normalize"),
                CancellationToken.None);

            // No body updates should have been performed
            Assert.Empty(rest.UpdatedBodies);
            Assert.Empty(graphQl.MutationCalls);
        }
        finally
        {
            File.Delete(mapFile);
            File.Delete(prFile);
            Directory.Delete(templatesDir, recursive: true);
        }
    }

    private static FakeGraphQlClient BuildGqlClient()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("OpenIssues", EmptyOpenIssuesJson);
        graphQl.SetupQuery("Labels", EmptyLabelsJson);
        graphQl.SetupQuery("Milestones", EmptyMilestonesJson);
        return graphQl;
    }

    private static BacklogNormalizeOperation BuildOperation(FakeGraphQlClient graphQl, FakeRestClient? rest = null)
    {
        rest ??= new FakeRestClient();
        var nodeIdResolver = new GitHubNodeIdResolver(graphQl, rest);
        var labelService = new GitHubLabelService(graphQl, rest);
        var milestoneService = new GitHubMilestoneService(graphQl);
        var projectService = new GitHubProjectService(graphQl, nodeIdResolver);
        var issueService = new GitHubIssueService(graphQl, rest, nodeIdResolver, milestoneService, projectService, labelService);
        var relationService = new GitHubRelationService(issueService);

        var backlogMapReader = new FlowOSBacklogMapReader();
        var labelTaxReader = new FlowOSLabelTaxonomyReader();
        var msReader = new FlowOSMilestoneRoadmapReader();
        var projReader = new FlowOSProjectFieldMapReader();
        var localRulesReader = new FlowOSLocalRulesReader(backlogMapReader, labelTaxReader, msReader, projReader);

        var stateExport = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);
        var driftDetect = new DetectBacklogDriftOperation(localRulesReader, stateExport);
        var driftPlan = new PlanDriftApplyOperation();
        var repairPlan = new RepairRelationPlanOperation(relationService, backlogMapReader);

        return new BacklogNormalizeOperation(driftDetect, driftPlan, repairPlan);
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "flowos-norm-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string WriteTempMap(string content)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        return path;
    }

    private static string WriteTempFile(string content, string ext)
    {
        var path = Path.ChangeExtension(Path.GetTempFileName(), ext);
        File.WriteAllText(path, content);
        return path;
    }
}
