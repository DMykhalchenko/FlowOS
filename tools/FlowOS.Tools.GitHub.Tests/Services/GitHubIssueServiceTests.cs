using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class GitHubIssueServiceTests
{
    private static readonly GitHubRepositoryRef Repo = new("org", "repo");

    private static string IssueJson(int number, string id = "issue-node-1", string title = "Test", string body = "", string? milestone = null, string[]? labels = null, string milestoneState = "OPEN")
    {
        var milestoneJson = milestone is null
            ? "null"
            : $@"{{""title"":""{milestone}"",""state"":""{milestoneState}"",""description"":null,""dueOn"":null,""id"":""milestone-node-1""}}";
        var labelsJson = labels is null ? "[]" : "[" + string.Join(",", labels.Select(l => $@"{{""name"":""{l}"",""color"":""aabbcc"",""description"":null,""id"":""label-{l}""}}")) + "]";
        return $@"{{
  ""repository"": {{
    ""issue"": {{
      ""id"": ""{id}"",
      ""number"": {number},
      ""title"": ""{title}"",
      ""body"": ""{body}"",
      ""state"": ""OPEN"",
      ""createdAt"": ""2024-01-01T00:00:00Z"",
      ""updatedAt"": ""2024-01-01T00:00:00Z"",
      ""author"": {{""login"": ""user""}},
      ""milestone"": {milestoneJson},
      ""labels"": {{""nodes"": {labelsJson}}},
      ""assignees"": {{""nodes"": []}},
      ""projectItems"": {{""nodes"": []}}
    }}
  }}
}}";
    }

    [Fact]
    public async Task GetIssueAsync_ReturnsIssue_WhenQuerySucceeds()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(42, title: "Hello"));
        var service = BuildService(graphQl);

        var result = await service.GetIssueAsync(Repo, 42, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value!.Number);
        Assert.Equal("Hello", result.Value.Title);
    }

    [Fact]
    public async Task GetIssueAsync_ReturnsFailure_WhenGraphQlErrors()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", _ => FakeGraphQlClient.ErrorResponse("not found"));
        var service = BuildService(graphQl);

        var result = await service.GetIssueAsync(Repo, 1, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("not found", result.Errors);
    }

    [Fact]
    public async Task CreateIssueAsync_SendsExpectedMutation()
    {
        var graphQl = new FakeGraphQlClient();
        // Repository resolution
        graphQl.SetupQuery("RepositoryId", @"{""repository"":{""id"":""repo-node-1""}}");
        // Create mutation response
        graphQl.SetupMutation("CreateIssue", @"{""createIssue"":{""issue"":{""id"":""issue-node-2"",""number"":10,""title"":""New Issue"",""body"":""""}}}");
        // Subsequent GetIssue call
        graphQl.SetupQuery("IssueByNumber", IssueJson(10, id: "issue-node-2", title: "New Issue"));

        var service = BuildService(graphQl);
        var result = await service.CreateIssueAsync(Repo, "New Issue", "body text", null, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(10, result.Value!.Number);

        var mutationCall = graphQl.MutationCalls.Single(c => c.OperationName == "CreateIssue");
        Assert.NotNull(mutationCall.Variables);
    }

    [Fact]
    public async Task CreateIssueAsync_AppliesLabels_WhenLabelNamesProvided()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("RepositoryId", @"{""repository"":{""id"":""repo-node-1""}}");
        graphQl.SetupMutation("CreateIssue", @"{""createIssue"":{""issue"":{""id"":""issue-node-2"",""number"":10,""title"":""T"",""body"":""""}}}");
        graphQl.SetupQuery("IssueByNumber", IssueJson(10, id: "issue-node-2"));
        // Labels query for ApplyLabels
        graphQl.SetupQuery("Labels", @"{""repository"":{""labels"":{""pageInfo"":{""hasNextPage"":false,""endCursor"":null},""nodes"":[{""name"":""bug"",""color"":""d73a4a"",""description"":null,""id"":""lbl-1""}]}}}");
        // AddLabelsToIssue mutation
        graphQl.SetupMutation("AddLabelsToIssue", @"{""addLabelsToLabelable"":{""clientMutationId"":null}}");

        var service = BuildService(graphQl);
        var result = await service.CreateIssueAsync(Repo, "T", "b", new[] { "bug" }, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var labelMutation = graphQl.MutationCalls.FirstOrDefault(c => c.OperationName == "AddLabelsToIssue");
        Assert.NotNull(labelMutation.OperationName);
    }

    [Fact]
    public async Task CreateIssueAsync_NoLabels_DoesNotCallAddLabels()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("RepositoryId", @"{""repository"":{""id"":""repo-node-1""}}");
        graphQl.SetupMutation("CreateIssue", @"{""createIssue"":{""issue"":{""id"":""issue-node-2"",""number"":10,""title"":""T"",""body"":""""}}}");
        graphQl.SetupQuery("IssueByNumber", IssueJson(10, id: "issue-node-2"));

        var service = BuildService(graphQl);
        var result = await service.CreateIssueAsync(Repo, "T", "b", null, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(graphQl.MutationCalls, c => c.OperationName == "AddLabelsToIssue");
    }

    [Fact]
    public async Task UpdateIssueBodyAsync_SendsMutation_WhenNotDryRun()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupMutation("UpdateIssueBody", @"{""updateIssue"":{""issue"":{""id"":""issue-node-1"",""body"":""new body""}}}");
        var service = BuildService(graphQl);

        var result = await service.UpdateIssueBodyAsync(new("issue-node-1"), "new body", dryRun: false, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(graphQl.MutationCalls, c => c.OperationName == "UpdateIssueBody");
    }

    [Fact]
    public async Task UpdateIssueBodyAsync_SkipsMutation_WhenDryRun()
    {
        var graphQl = new FakeGraphQlClient();
        var service = BuildService(graphQl);

        var result = await service.UpdateIssueBodyAsync(new("issue-node-1"), "new body", dryRun: true, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(graphQl.MutationCalls);
    }

    [Fact]
    public async Task UpdateIssueBodyAsync_ReturnsFailure_WhenGraphQlErrors()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupMutation("UpdateIssueBody", _ => FakeGraphQlClient.ErrorResponse("forbidden"));
        var service = BuildService(graphQl);

        var result = await service.UpdateIssueBodyAsync(new("issue-node-1"), "x", dryRun: false, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("forbidden", result.Errors);
    }

    [Fact]
    public async Task AddSubIssueAsync_SendsMutation_WithParentAndChildNodeIds()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupMutation("AddSubIssue", @"{""addSubIssue"":{""issue"":{""number"":10},""subIssue"":{""number"":42}}}");
        var service = BuildService(graphQl);

        var result = await service.AddSubIssueAsync(new("parent-node"), new("child-node"), dryRun: false, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var call = Assert.Single(graphQl.MutationCalls, c => c.OperationName == "AddSubIssue");
        Assert.Equal("parent-node", call.Variables!.GetType().GetProperty("issueId")!.GetValue(call.Variables));
        Assert.Equal("child-node", call.Variables!.GetType().GetProperty("subIssueId")!.GetValue(call.Variables));
    }

    [Fact]
    public async Task AddSubIssueAsync_SkipsMutation_WhenDryRun()
    {
        var graphQl = new FakeGraphQlClient();
        var service = BuildService(graphQl);

        var result = await service.AddSubIssueAsync(new("parent-node"), new("child-node"), dryRun: true, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(graphQl.MutationCalls);
    }

    [Fact]
    public async Task AddSubIssueAsync_ReturnsFailure_WhenGraphQlErrors()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupMutation("AddSubIssue", _ => FakeGraphQlClient.ErrorResponse("forbidden"));
        var service = BuildService(graphQl);

        var result = await service.AddSubIssueAsync(new("parent-node"), new("child-node"), dryRun: false, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains("forbidden", result.Errors);
    }

    [Fact]
    public async Task GetIssueAsync_ParsesMilestoneState_Correctly()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("IssueByNumber", IssueJson(7, milestone: "M1", milestoneState: "CLOSED"));
        var service = BuildService(graphQl);

        var result = await service.GetIssueAsync(Repo, 7, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value!.Milestone);
        Assert.Equal("M1", result.Value.Milestone!.Title);
        Assert.Equal("CLOSED", result.Value.Milestone.State);
    }

    [Fact]
    public async Task AssignMilestoneAsync_ReturnsFailure_NotException()
    {
        var graphQl = new FakeGraphQlClient();
        var milestoneService = new GitHubMilestoneService(graphQl);

#pragma warning disable CS0618
        var result = await milestoneService.AssignMilestoneAsync(new("issue-node-1"), "M1", CancellationToken.None);
#pragma warning restore CS0618

        Assert.False(result.IsSuccess);
        Assert.Single(result.Errors);
        Assert.Contains("repository context", result.Errors[0], StringComparison.OrdinalIgnoreCase);
    }

    private static GitHubIssueService BuildService(FakeGraphQlClient graphQl)
    {
        var rest = new FakeRestClient();
        var nodeIdResolver = new GitHubNodeIdResolver(graphQl, rest);
        var labelService = new GitHubLabelService(graphQl, rest);
        var milestoneService = new GitHubMilestoneService(graphQl);
        var projectService = new GitHubProjectService(graphQl, nodeIdResolver);
        return new GitHubIssueService(graphQl, rest, nodeIdResolver, milestoneService, projectService, labelService);
    }
}
