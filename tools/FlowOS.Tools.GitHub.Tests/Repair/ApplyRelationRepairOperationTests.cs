using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Repair.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Repair;

public sealed class ApplyRelationRepairOperationTests
{
    private static readonly GitHubRepositoryRef DefaultRepo = new("org", "repo");

    private static string IssueJson(int number, string body)
    {
        var escaped = body.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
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
                  "author": {"login":"user"},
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

    [Fact]
    public async Task Execute_DryRun_DoesNotUpdateIssueBody()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Some body text"));
        var rest = new FakeRestClient();
        var op = BuildOperation(graphQl, rest);

        var plan = PlanWithSafeAction(10, 42);
        var result = await op.ExecuteAsync(new ApplyRelationRepairCommand(DefaultRepo, plan, DryRun: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(rest.UpdatedBodies);
    }

    [Fact]
    public async Task Execute_WithConfirm_UpdatesIssueBody()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Some body text"));
        graphQl.SetupMutation("UpdateIssueBody", """{"updateIssue":{"issue":{"id":"issue-42"}}}""");
        var rest = new FakeRestClient();
        var op = BuildOperation(graphQl, rest);

        var plan = PlanWithSafeAction(10, 42);
        var result = await op.ExecuteAsync(new ApplyRelationRepairCommand(DefaultRepo, plan, DryRun: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        // Issue service uses GraphQL mutation for body updates
        Assert.Single(graphQl.MutationCalls, c => c.OperationName == "UpdateIssueBody");
        var mutBody = graphQl.MutationCalls.Single(c => c.OperationName == "UpdateIssueBody")
            .Variables!.GetType().GetProperty("body")?.GetValue(
                graphQl.MutationCalls.Single(c => c.OperationName == "UpdateIssueBody").Variables) as string;
        Assert.NotNull(mutBody);
        Assert.Contains("Parent relation: #10", mutBody);
    }

    [Fact]
    public async Task Execute_DoesNotAddDuplicateParentRelationLine()
    {
        var graphQl = new FakeGraphQlClient();
        // Issue already has the parent relation in its body
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Some body text\n\nParent relation: #10"));
        var rest = new FakeRestClient();
        var op = BuildOperation(graphQl, rest);

        var plan = PlanWithSafeAction(10, 42);
        var result = await op.ExecuteAsync(new ApplyRelationRepairCommand(DefaultRepo, plan, DryRun: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        // EnsureParentRelationAsync returns NoChange when relation is already present → no body update
        Assert.Empty(rest.UpdatedBodies);
    }

    [Fact]
    public async Task Execute_SkipsManualOnlyActions()
    {
        var graphQl = new FakeGraphQlClient();
        var rest = new FakeRestClient();
        var op = BuildOperation(graphQl, rest);

        var plan = new RelationRepairPlan
        {
            GeneratedAt = "2026-05-31T00:00:00Z",
            Owner = DefaultRepo.Owner,
            Repository = DefaultRepo.Name,
            Actions = new[]
            {
                new RelationRepairAction
                {
                    ParentIssueNumber = 10,
                    ChildIssueNumber = 42,
                    Classification = RelationRepairClassification.ManualOnly,
                    Reason = "Conflict",
                }
            }
        };

        var result = await op.ExecuteAsync(new ApplyRelationRepairCommand(DefaultRepo, plan, DryRun: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        // ManualOnly actions are not passed to EnsureParentRelationAsync at all
        Assert.Empty(graphQl.QueryCalls);
        Assert.Empty(rest.UpdatedBodies);
    }

    [Fact]
    public async Task Execute_PreservesExistingBodyContent()
    {
        const string originalBody = "## Objective\n\nImplement the feature.\n\n## Definition of done\n\n- [ ] Tests pass";
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(7, originalBody));
        // UpdateIssueBody mutation uses GraphQL, not REST. Set it up to succeed.
        graphQl.SetupMutation("UpdateIssueBody", """{"updateIssue":{"issue":{"id":"issue-7"}}}""");
        var rest = new FakeRestClient();
        var op = BuildOperation(graphQl, rest);

        var plan = PlanWithSafeAction(3, 7);
        var result = await op.ExecuteAsync(new ApplyRelationRepairCommand(DefaultRepo, plan, DryRun: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        // The mutation should have been called; verify via graphQl.MutationCalls
        var mutation = graphQl.MutationCalls.Single(c => c.OperationName == "UpdateIssueBody");
        Assert.NotNull(mutation.Variables);
        // The body passed to the mutation should contain the original text and the new relation
        var bodyProp = mutation.Variables!.GetType().GetProperty("body")?.GetValue(mutation.Variables) as string;
        Assert.NotNull(bodyProp);
        Assert.Contains("Implement the feature", bodyProp);
        Assert.Contains("Parent relation: #3", bodyProp);
    }

    private static RelationRepairPlan PlanWithSafeAction(int parent, int child) => new()
    {
        GeneratedAt = "2026-05-31T00:00:00Z",
        Owner = DefaultRepo.Owner,
        Repository = DefaultRepo.Name,
        Actions = new[]
        {
            new RelationRepairAction
            {
                ParentIssueNumber = parent,
                ChildIssueNumber = child,
                Classification = RelationRepairClassification.SafeToApply,
                Reason = "Missing relation.",
                ProposedAddition = $"Parent relation: #{parent}",
            }
        }
    };

    private static ApplyRelationRepairOperation BuildOperation(FakeGraphQlClient graphQl, FakeRestClient rest)
    {
        var nodeIdResolver = new GitHubNodeIdResolver(graphQl, rest);
        var labelService = new GitHubLabelService(graphQl, rest);
        var milestoneService = new GitHubMilestoneService(graphQl);
        var projectService = new GitHubProjectService(graphQl, nodeIdResolver);
        var issueService = new GitHubIssueService(graphQl, rest, nodeIdResolver, milestoneService, projectService, labelService);
        var relationService = new GitHubRelationService(issueService);
        return new ApplyRelationRepairOperation(relationService);
    }
}
