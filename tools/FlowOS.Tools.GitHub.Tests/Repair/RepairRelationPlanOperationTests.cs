using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Repair.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Repair;

public sealed class RepairRelationPlanOperationTests
{
    private static readonly GitHubRepositoryRef DefaultRepo = new("org", "repo");

    private static string IssueJson(int number, string body, int? nativeParent = null)
    {
        var escaped = body.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
        var parentJson = nativeParent is int p ? $$"""{"number": {{p}}}""" : "null";
        return $$"""
            {
              "repository": {
                "issue": {
                  "id": "issue-{{number}}",
                  "number": {{number}},
                  "title": "Issue {{number}}",
                  "body": "{{escaped}}",
                  "state": "OPEN",
                  "createdAt": "2024-01-01T00:00:00Z",
                  "updatedAt": "2024-01-01T00:00:00Z",
                  "parent": {{parentJson}},
                  "author": {"login": "user"},
                  "milestone": null,
                  "labels": {"nodes": []},
                  "assignees": {"nodes": []},
                  "projectItems": {"nodes": []},
                  "closingIssuesReferences": {"nodes": []}
                }
              }
            }
            """;
    }

    private static string MinimalBacklogMap(int parent, params int[] children)
    {
        var childrenJson = string.Join(",", children);
        return $$"""
            {
              "Generated": "2026-05-31",
              "Repository": "org/repo",
              "Groups": [
                {
                  "Name": "Test Group",
                  "Description": "Test",
                  "RecommendedMilestone": "M0",
                  "RecommendedWorkType": "Implementation",
                  "Relations": [
                    { "Parent": {{parent}}, "Children": [{{childrenJson}}], "Notes": "" }
                  ]
                }
              ],
              "OpenDecisions": []
            }
            """;
    }

    [Fact]
    public async Task Execute_ClassifiesMissingRelation_AsSafeToApply()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "No relation here"));

        var mapFile = WriteTempMap(MinimalBacklogMap(10, 42));
        try
        {
            var op = BuildOperation(graphQl);
            var result = await op.ExecuteAsync(new RepairRelationPlanCommand(DefaultRepo, mapFile), CancellationToken.None);

            Assert.True(result.IsSuccess);
            var action = result.Value!.Actions.Single(a => a.ChildIssueNumber == 42);
            Assert.Equal(RelationRepairClassification.SafeToApply, action.Classification);
            Assert.Equal("Native sub-issue: #42 -> parent #10", action.ProposedAddition);
        }
        finally { File.Delete(mapFile); }
    }

    [Fact]
    public async Task Execute_ClassifiesPresentRelation_AsAlreadyPresent()
    {
        var graphQl = new FakeGraphQlClient();
        // Native sub-issue relation present (parent #10) — body mirror alone no longer counts as present.
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "", nativeParent: 10));

        var mapFile = WriteTempMap(MinimalBacklogMap(10, 42));
        try
        {
            var op = BuildOperation(graphQl);
            var result = await op.ExecuteAsync(new RepairRelationPlanCommand(DefaultRepo, mapFile), CancellationToken.None);

            Assert.True(result.IsSuccess);
            var action = result.Value!.Actions.Single(a => a.ChildIssueNumber == 42);
            Assert.Equal(RelationRepairClassification.AlreadyPresent, action.Classification);
        }
        finally { File.Delete(mapFile); }
    }

    [Fact]
    public async Task Execute_ClassifiesConflictingRelation_AsManualOnly()
    {
        var graphQl = new FakeGraphQlClient();
        // Issue 42 has parent #99 but map says parent should be #10
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: #99"));

        var mapFile = WriteTempMap(MinimalBacklogMap(10, 42));
        try
        {
            var op = BuildOperation(graphQl);
            var result = await op.ExecuteAsync(new RepairRelationPlanCommand(DefaultRepo, mapFile), CancellationToken.None);

            Assert.True(result.IsSuccess);
            var action = result.Value!.Actions.Single(a => a.ChildIssueNumber == 42);
            Assert.Equal(RelationRepairClassification.ManualOnly, action.Classification);
        }
        finally { File.Delete(mapFile); }
    }

    [Fact]
    public async Task Execute_NeverAutoAppliesConflictingRelation()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(5, "Parent relation: #99"));

        var mapFile = WriteTempMap(MinimalBacklogMap(10, 5));
        try
        {
            var op = BuildOperation(graphQl);
            var result = await op.ExecuteAsync(new RepairRelationPlanCommand(DefaultRepo, mapFile), CancellationToken.None);

            Assert.True(result.IsSuccess);
            var safePlan = result.Value!.Actions.Where(a => a.Classification == RelationRepairClassification.SafeToApply);
            Assert.DoesNotContain(safePlan, a => a.ChildIssueNumber == 5);
        }
        finally { File.Delete(mapFile); }
    }

    [Fact]
    public async Task Execute_MultipleMissingRelations_AllSafeToApply()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", _ =>
        {
            // Return no relation for any issue
            return FakeGraphQlClient.ErrorResponse("not used")
                with { Data = System.Text.Json.JsonDocument.Parse(IssueJson(0, "no relation")).RootElement };
        });

        // Set up individual issues
        graphQl.SetupQuery("IssueByNumber", IssueJson(11, "No parent"));
        var graphQl2 = new FakeGraphQlClient();
        graphQl2.SetupQuery("IssueByNumber", IssueJson(12, "No parent"));

        // Use a single graphql client that returns no-parent for any query
        var singleGql = new FakeGraphQlClient();
        singleGql.SetupQuery("IssueByNumber", (vars) =>
        {
            // Return the same no-relation body regardless of issue number
            var resp = System.Text.Json.JsonDocument.Parse(IssueJson(99, "no relation"));
            return new FlowOS.Tools.GitHub.GraphQL.GraphQlResponse(resp.RootElement.Clone(), Array.Empty<FlowOS.Tools.GitHub.GraphQL.GraphQlError>(), null);
        });

        var mapFile = WriteTempMap(MinimalBacklogMap(10, 11, 12));
        try
        {
            var op = BuildOperation(singleGql);
            var result = await op.ExecuteAsync(new RepairRelationPlanCommand(DefaultRepo, mapFile), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(2, result.Value!.SafeToApplyCount);
        }
        finally { File.Delete(mapFile); }
    }

    [Fact]
    public void FlattenBacklogMap_WarnsDuplicate_WhenChildHasTwoParents()
    {
        var map = new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSBacklogMap
        {
            Groups = new[]
            {
                new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSBacklogGroup
                {
                    Name = "Group A",
                    Relations = new[]
                    {
                        new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSBacklogRelation
                        {
                            Parent = 10, Children = new[] { 42 }
                        }
                    }
                },
                new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSBacklogGroup
                {
                    Name = "Group B",
                    Relations = new[]
                    {
                        new FlowOS.Tools.GitHub.LocalRules.Models.FlowOSBacklogRelation
                        {
                            Parent = 99, Children = new[] { 42 }
                        }
                    }
                }
            }
        };

        var (flatMap, warnings) = RepairRelationPlanOperation.FlattenBacklogMap(map);

        Assert.Single(warnings);
        Assert.Contains("42", warnings[0]);
        Assert.Contains("#10", warnings[0]);
        Assert.Contains("#99", warnings[0]);
        Assert.Equal(99, flatMap[42]); // Last-group wins
    }

    [Fact]
    public async Task Execute_ReturnsFailure_WhenBacklogMapMissing()
    {
        var graphQl = new FakeGraphQlClient();
        var op = BuildOperation(graphQl);
        var result = await op.ExecuteAsync(
            new RepairRelationPlanCommand(DefaultRepo, "/nonexistent/backlog-map.json"),
            CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    private static RepairRelationPlanOperation BuildOperation(FakeGraphQlClient graphQl)
    {
        var rest = new FakeRestClient();
        var nodeIdResolver = new GitHubNodeIdResolver(graphQl, rest);
        var labelService = new GitHubLabelService(graphQl, rest);
        var milestoneService = new GitHubMilestoneService(graphQl);
        var projectService = new GitHubProjectService(graphQl, nodeIdResolver);
        var issueService = new GitHubIssueService(graphQl, rest, nodeIdResolver, milestoneService, projectService, labelService);
        var relationService = new GitHubRelationService(issueService);
        var backlogMapReader = new FlowOSBacklogMapReader();
        return new RepairRelationPlanOperation(relationService, backlogMapReader);
    }

    private static string WriteTempMap(string content)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        return path;
    }
}
