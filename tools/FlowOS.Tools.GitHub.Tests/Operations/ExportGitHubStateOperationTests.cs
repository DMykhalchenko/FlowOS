using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class ExportGitHubStateOperationTests
{
    private static readonly GitHubRepositoryRef Repository = new("org", "repo");

    [Fact]
    public async Task ExecuteAsync_ExtractsBodyMirrorRelations_FromIssueBody()
    {
        // Issue body contains "Parent relation: #10" — should be extracted into state.Relations
        var issueJson = "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[" +
            "{\"id\":\"issue-id-11\",\"number\":11,\"title\":\"Child\",\"body\":\"## Section\\nParent relation: #10\",\"state\":\"OPEN\",\"milestone\":null,\"labels\":{\"nodes\":[]},\"projectItems\":{\"nodes\":[]}}" +
            "]}}}";
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("OpenIssues", issueJson);
        graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"nodes\":[]}}}");
        graphQl.SetupQuery("Milestones", "{\"repository\":{\"milestones\":{\"nodes\":[]}}}");

        var labelService = new GitHubLabelService(graphQl, new FakeRestClient());
        var milestoneService = new GitHubMilestoneService(graphQl);
        var operation = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);

        var result = await operation.ExecuteAsync(new ExportGitHubStateCommand(Repository, null, string.Empty), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var snapshot = result.Value!;
        var relation = Assert.Single(snapshot.Relations);
        Assert.Equal(10, relation.ParentIssueNumber);
        Assert.Equal(11, relation.ChildIssueNumber);
        Assert.Equal("BodyMirror", relation.Source);
    }

    [Fact]
    public async Task ExecuteAsync_ExtractsBodyMirrorRelations_UrlForm()
    {
        var body = "Parent relation: https://github.com/org/repo/issues/20";
        var issueJson = "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[" +
            $"{{\"id\":\"issue-id-21\",\"number\":21,\"title\":\"Child\",\"body\":\"{body}\",\"state\":\"OPEN\",\"milestone\":null,\"labels\":{{\"nodes\":[]}},\"projectItems\":{{\"nodes\":[]}}}}" +
            "]}}}";
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("OpenIssues", issueJson);
        graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"nodes\":[]}}}");
        graphQl.SetupQuery("Milestones", "{\"repository\":{\"milestones\":{\"nodes\":[]}}}");

        var labelService = new GitHubLabelService(graphQl, new FakeRestClient());
        var milestoneService = new GitHubMilestoneService(graphQl);
        var operation = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);

        var result = await operation.ExecuteAsync(new ExportGitHubStateCommand(Repository, null, string.Empty), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var relation = Assert.Single(result.Value!.Relations);
        Assert.Equal(20, relation.ParentIssueNumber);
        Assert.Equal(21, relation.ChildIssueNumber);
        Assert.Equal("BodyMirror", relation.Source);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyRelations_WhenNoBodiesContainMirror()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("OpenIssues", "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"issue-id\",\"number\":1,\"title\":\"No mirror\",\"body\":\"No parent relation here.\",\"state\":\"OPEN\",\"milestone\":null,\"labels\":{\"nodes\":[]},\"projectItems\":{\"nodes\":[]}}]}}}");
        graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"nodes\":[]}}}");
        graphQl.SetupQuery("Milestones", "{\"repository\":{\"milestones\":{\"nodes\":[]}}}");

        var labelService = new GitHubLabelService(graphQl, new FakeRestClient());
        var milestoneService = new GitHubMilestoneService(graphQl);
        var operation = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);

        var result = await operation.ExecuteAsync(new ExportGitHubStateCommand(Repository, null, string.Empty), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Relations);
    }

    [Fact]
    public async Task ExecuteAsync_IncludesWarningsForUnsupportedSnapshotSections()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("OpenIssues", "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"issue-id\",\"number\":1,\"title\":\"Test issue\",\"state\":\"OPEN\",\"milestone\":null,\"labels\":{\"nodes\":[{\"name\":\"type:task\"}]},\"projectItems\":{\"nodes\":[{\"id\":\"proj-1\"}]}}]}}}");
        graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"nodes\":[{\"name\":\"type:task\",\"color\":\"ffffff\",\"description\":\"desc\",\"id\":\"lbl-1\"}]}}}");
        graphQl.SetupQuery("Milestones", "{\"repository\":{\"milestones\":{\"nodes\":[{\"title\":\"Alpha\",\"description\":null,\"state\":\"open\",\"dueOn\":null,\"id\":\"ms-1\"}]}}}");

        var labelService = new GitHubLabelService(graphQl, new FakeRestClient());
        var milestoneService = new GitHubMilestoneService(graphQl);
        var operation = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);

        var result = await operation.ExecuteAsync(new ExportGitHubStateCommand(Repository, "Test Project", ".tmp/out.json"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var snapshot = result.Value!;
        Assert.Contains(snapshot.Warnings, w => w.Contains("Project item snapshots are not exported"));
        Assert.Contains(snapshot.Warnings, w => w.Contains("Pull request snapshots are not exported"));
        Assert.Contains(snapshot.Warnings, w => w.Contains("Native sub-issue relation snapshots are not exported"));
        Assert.Empty(snapshot.ProjectItems);
        Assert.Empty(snapshot.PullRequests);
    }
}
