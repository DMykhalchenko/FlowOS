using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class GitHubRelationServiceTests
{
    private static readonly GitHubRepositoryRef DefaultRepo = new("org", "repo");

    private static string IssueJson(int number, string body, int? nativeParent = null)
    {
        var escapedBody = body.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
        var parentJson = nativeParent is int p ? $@"{{""number"": {p}}}" : "null";
        return $@"{{
  ""repository"": {{
    ""issue"": {{
      ""id"": ""issue-{number}"",
      ""number"": {number},
      ""title"": ""Issue {number}"",
      ""body"": ""{escapedBody}"",
      ""state"": ""OPEN"",
      ""createdAt"": ""2024-01-01T00:00:00Z"",
      ""updatedAt"": ""2024-01-01T00:00:00Z"",
      ""parent"": {parentJson},
      ""author"": {{""login"":""user""}},
      ""milestone"": null,
      ""labels"": {{""nodes"": []}},
      ""assignees"": {{""nodes"": []}},
      ""projectItems"": {{""nodes"": []}},
      ""closingIssuesReferences"": {{""nodes"": []}}
    }}
  }}
}}";
    }

    // Routes IssueByNumber responses by the requested issue number so parent + child can differ in one test.
    private static void SetupIssues(FakeGraphQlClient graphQl, params (int Number, string Body, int? NativeParent)[] issues)
    {
        var map = issues.ToDictionary(i => i.Number, i => IssueJson(i.Number, i.Body, i.NativeParent));
        graphQl.SetupQuery("IssueByNumber", vars =>
        {
            var number = (int)vars!.GetType().GetProperty("number")!.GetValue(vars)!;
            return FakeGraphQlClient.BuildResponsePublic(map[number]);
        });
    }

    [Fact]
    public async Task AuditRelationsAsync_DetectsPresent_WhenNativeParentMatches()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "", nativeParent: 10));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        Assert.Equal(RelationStatus.Present, relation.Status);
        Assert.Equal(RelationEvidenceSource.Native, relation.EvidenceSource);
        Assert.Equal(10, relation.ParentIssueNumber);
        Assert.Equal(42, relation.ChildIssueNumber);
    }

    [Fact]
    public async Task AuditRelationsAsync_DetectsMissing_WhenBodyMirrorPresentButNativeAbsent()
    {
        // The core bug fix: a body mirror is NOT a native relation, so it must report Missing (repairable).
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: #10"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        Assert.Equal(RelationStatus.Missing, relation.Status);
        Assert.Equal(RelationEvidenceSource.BodyMirror, relation.EvidenceSource);
    }

    [Fact]
    public async Task AuditRelationsAsync_DetectsMissing_WhenNoRelationAtAll()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "No relation here"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        Assert.Equal(RelationStatus.Missing, relation.Status);
        Assert.Equal(RelationEvidenceSource.Missing, relation.EvidenceSource);
    }

    [Fact]
    public async Task AuditRelationsAsync_DetectsConflicting_WhenNativeParentDiffers()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "", nativeParent: 99));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        Assert.Equal(RelationStatus.Conflicting, relation.Status);
        Assert.Equal(RelationEvidenceSource.Native, relation.EvidenceSource);
    }

    [Fact]
    public async Task AuditRelationsAsync_DetectsConflicting_WhenBodyHasDifferentParentNumber()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: #99"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        Assert.Equal(RelationStatus.Conflicting, relation.Status);
    }

    [Fact]
    public async Task AuditRelationsAsync_SameIssueNumberInDifferentRepo_NotTreatedAsSameIssue()
    {
        // Issue 42 has a body mirror pointing to org/other-repo#10 via URL; expected parent is org/repo#10.
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: https://github.com/org/other-repo/issues/10"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        Assert.Equal(RelationStatus.ManualVerificationRequired, relation.Status);
        Assert.Equal("org", relation.ParentRepository!.Owner);
        Assert.Equal("other-repo", relation.ParentRepository.Name);
    }

    [Fact]
    public async Task AuditRelationsAsync_ShortFormBodyMirror_ResolvesAgainstChildRepository()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: #10"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        // Short form resolves against the child's repo; native relation is absent so this is repairable.
        Assert.Equal(DefaultRepo.Owner, relation.ParentRepository!.Owner);
        Assert.Equal(DefaultRepo.Name, relation.ParentRepository.Name);
        Assert.Equal(RelationStatus.Missing, relation.Status);
        Assert.Equal(RelationEvidenceSource.BodyMirror, relation.EvidenceSource);
    }

    [Fact]
    public async Task AuditRelationsAsync_FullUrlBodyMirror_ResolvesExplicitRepository()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: https://github.com/org/repo/issues/10"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        Assert.Equal("org", relation.ParentRepository!.Owner);
        Assert.Equal("repo", relation.ParentRepository.Name);
        Assert.Equal(RelationStatus.Missing, relation.Status);
    }

    [Fact]
    public async Task AuditRelationsAsync_IncludesRepositoryInReport()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(1, ""));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [1] = 5 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value!.CheckedRepository);
        Assert.Equal(DefaultRepo.FullName, result.Value.CheckedRepository!.FullName);
    }

    [Fact]
    public async Task EnsureParentRelationAsync_NativePreferred_AddsSubIssue_WhenNativeMissing()
    {
        var graphQl = new FakeGraphQlClient();
        SetupIssues(graphQl, (42, "", null), (10, "", null));
        graphQl.SetupMutation("AddSubIssue", _ => FakeGraphQlClient.BuildResponsePublic(@"{""addSubIssue"":{""issue"":{""number"":10},""subIssue"":{""number"":42}}}"));
        var service = BuildService(graphQl);

        var result = await service.EnsureParentRelationAsync(DefaultRepo, 10, 42, GitHubRelationMode.NativePreferred, dryRun: false, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("AddSubIssue", graphQl.MutationCalls.Select(c => c.OperationName));
        // Native success must NOT fall back to writing a body mirror.
        Assert.DoesNotContain("UpdateIssueBody", graphQl.MutationCalls.Select(c => c.OperationName));
    }

    [Fact]
    public async Task EnsureParentRelationAsync_NativePreferred_NoChange_WhenNativeAlreadyPresent()
    {
        var graphQl = new FakeGraphQlClient();
        SetupIssues(graphQl, (42, "", 10));
        var service = BuildService(graphQl);

        var result = await service.EnsureParentRelationAsync(DefaultRepo, 10, 42, GitHubRelationMode.NativePreferred, dryRun: false, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(graphQl.MutationCalls);
    }

    [Fact]
    public async Task EnsureParentRelationAsync_NativePreferred_Fails_WhenDifferentNativeParent()
    {
        var graphQl = new FakeGraphQlClient();
        SetupIssues(graphQl, (42, "", 99));
        var service = BuildService(graphQl);

        var result = await service.EnsureParentRelationAsync(DefaultRepo, 10, 42, GitHubRelationMode.NativePreferred, dryRun: false, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Empty(graphQl.MutationCalls);
    }

    [Fact]
    public async Task EnsureParentRelationAsync_NativePreferred_DryRun_DoesNotMutate()
    {
        var graphQl = new FakeGraphQlClient();
        SetupIssues(graphQl, (42, "", null), (10, "", null));
        var service = BuildService(graphQl);

        var result = await service.EnsureParentRelationAsync(DefaultRepo, 10, 42, GitHubRelationMode.NativePreferred, dryRun: true, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(graphQl.MutationCalls);
        Assert.Contains("Would add", result.Value!.PatchDescription);
    }

    [Fact]
    public async Task EnsureParentRelationAsync_BodyMirrorOnly_AppendsBodyLine()
    {
        var graphQl = new FakeGraphQlClient();
        SetupIssues(graphQl, (42, "", null));
        graphQl.SetupMutation("UpdateIssueBody", _ => FakeGraphQlClient.BuildResponsePublic(@"{""updateIssue"":{""issue"":{""id"":""issue-42"",""body"":""x""}}}"));
        var service = BuildService(graphQl);

        var result = await service.EnsureParentRelationAsync(DefaultRepo, 10, 42, GitHubRelationMode.BodyMirrorOnly, dryRun: false, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("UpdateIssueBody", graphQl.MutationCalls.Select(c => c.OperationName));
        Assert.DoesNotContain("AddSubIssue", graphQl.MutationCalls.Select(c => c.OperationName));
    }

    private static GitHubRelationService BuildService(FakeGraphQlClient graphQl)
    {
        var rest = new FakeRestClient();
        var nodeIdResolver = new GitHubNodeIdResolver(graphQl, rest);
        var labelService = new GitHubLabelService(graphQl, rest);
        var milestoneService = new GitHubMilestoneService(graphQl);
        var projectService = new GitHubProjectService(graphQl, nodeIdResolver);
        var issueService = new GitHubIssueService(graphQl, rest, nodeIdResolver, milestoneService, projectService, labelService);
        return new GitHubRelationService(issueService);
    }
}
