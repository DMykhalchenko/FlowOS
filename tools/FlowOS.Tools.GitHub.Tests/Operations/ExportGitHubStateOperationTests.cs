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
        Assert.Contains(snapshot.Warnings, w => w.Contains("Relation snapshots are not exported"));
        Assert.Empty(snapshot.ProjectItems);
        Assert.Empty(snapshot.PullRequests);
    }
}
