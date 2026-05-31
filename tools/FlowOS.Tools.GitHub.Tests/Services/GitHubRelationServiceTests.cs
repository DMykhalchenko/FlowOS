using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class GitHubRelationServiceTests
{
    private static readonly GitHubRepositoryRef DefaultRepo = new("org", "repo");
    private static readonly GitHubRepositoryRef OtherRepo = new("org", "other-repo");

    private static string IssueJson(int number, string body)
    {
        var escapedBody = body.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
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

    [Fact]
    public async Task AuditRelationsAsync_DetectsPresent_WhenBodyMirrorMatchesExpectedParent()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: #10"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        Assert.Equal(RelationStatus.Present, relation.Status);
        Assert.Equal(10, relation.ParentIssueNumber);
        Assert.Equal(42, relation.ChildIssueNumber);
    }

    [Fact]
    public async Task AuditRelationsAsync_DetectsMissing_WhenBodyHasNoParentRelation()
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
        // Issue 42 in org/repo has parent relation pointing to org/other-repo#10 via URL.
        // Expected parent is org/repo#10 (same number, different repo) — should require manual verification.
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: https://github.com/org/other-repo/issues/10"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = result.Value!.Relations.Single();
        // Parent issue number matches (10) but repo differs — ManualVerificationRequired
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
        // Short form resolves against child's repo (DefaultRepo)
        Assert.Equal(DefaultRepo.Owner, relation.ParentRepository!.Owner);
        Assert.Equal(DefaultRepo.Name, relation.ParentRepository.Name);
        Assert.Equal(RelationStatus.Present, relation.Status);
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
        Assert.Equal(RelationStatus.Present, relation.Status);
    }

    [Fact]
    public async Task AuditRelationsAsync_MissingRepositoryContext_DefaultsToProvidedRepository()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, "Parent relation: #10"));
        var service = BuildService(graphQl);

        var result = await service.AuditRelationsAsync(new Dictionary<int, int> { [42] = 10 }, DefaultRepo, GitHubRelationMode.AuditOnly, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(DefaultRepo.FullName, result.Value!.CheckedRepository!.FullName);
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
