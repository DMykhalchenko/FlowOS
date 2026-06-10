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
        graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[]}}}");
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
        graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[]}}}");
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
        graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[]}}}");
        graphQl.SetupQuery("Milestones", "{\"repository\":{\"milestones\":{\"nodes\":[]}}}");

        var labelService = new GitHubLabelService(graphQl, new FakeRestClient());
        var milestoneService = new GitHubMilestoneService(graphQl);
        var operation = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);

        var result = await operation.ExecuteAsync(new ExportGitHubStateCommand(Repository, null, string.Empty), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Relations);
    }

    [Fact]
    public async Task ExecuteAsync_IncludesProjectItemsPullRequestsAndNativeRelations()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("OpenIssues", "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"issue-id\",\"number\":2,\"title\":\"Test issue\",\"body\":\"Parent relation: #1\",\"state\":\"OPEN\",\"milestone\":null,\"labels\":{\"nodes\":[{\"name\":\"type:task\"}]},\"projectItems\":{\"nodes\":[{\"id\":\"proj-1\"}]}}]}}}");
        graphQl.SetupQuery("OpenIssueRelations", "{\"repository\":{\"issues\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"number\":1,\"parent\":null,\"subIssues\":{\"nodes\":[{\"number\":2}]}}]}}}");
        graphQl.SetupQuery("ProjectV2ByTitle", "{\"user\":{\"projectsV2\":{\"nodes\":[{\"id\":\"project-1\",\"title\":\"Test Project\"}]}},\"organization\":null}");
        graphQl.SetupQuery("ProjectItemsWithFieldValues", "{\"node\":{\"items\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"item-1\",\"content\":{\"__typename\":\"Issue\",\"number\":2,\"title\":\"Test issue\",\"state\":\"OPEN\",\"body\":\"\",\"labels\":{\"nodes\":[]},\"milestone\":null},\"fieldValues\":{\"nodes\":[{\"field\":{\"name\":\"Status\"},\"name\":\"Ready\"}]}}]}}}");
        graphQl.SetupQuery("OpenPullRequests", "{\"repository\":{\"pullRequests\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"id\":\"pr-id\",\"number\":7,\"title\":\"PR\",\"body\":\"Closes #2\",\"state\":\"OPEN\",\"milestone\":{\"title\":\"Alpha\"},\"labels\":{\"nodes\":[{\"name\":\"type:task\"}]},\"projectItems\":{\"nodes\":[{\"id\":\"pr-project-item\"}]},\"closingIssuesReferences\":{\"nodes\":[{\"number\":2,\"title\":\"Test issue\"}]}}]}}}");
        graphQl.SetupQuery("Labels", "{\"repository\":{\"labels\":{\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null},\"nodes\":[{\"name\":\"type:task\",\"color\":\"ffffff\",\"description\":\"desc\",\"id\":\"lbl-1\"}]}}}");
        graphQl.SetupQuery("Milestones", "{\"repository\":{\"milestones\":{\"nodes\":[{\"title\":\"Alpha\",\"description\":null,\"state\":\"open\",\"dueOn\":null,\"id\":\"ms-1\"}]}}}");

        var labelService = new GitHubLabelService(graphQl, new FakeRestClient());
        var milestoneService = new GitHubMilestoneService(graphQl);
        var operation = new ExportGitHubStateOperation(graphQl, labelService, milestoneService);

        var result = await operation.ExecuteAsync(new ExportGitHubStateCommand(Repository, "Test Project", ".tmp/out.json"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var snapshot = result.Value!;
        Assert.Empty(snapshot.Warnings);

        var projectItem = Assert.Single(snapshot.ProjectItems);
        Assert.Equal("item-1", projectItem.ItemId);
        Assert.Equal("Issue", projectItem.ContentType);
        Assert.Equal(2, projectItem.IssueNumber);
        Assert.Equal("Test Project", projectItem.ProjectTitle);
        Assert.Contains(projectItem.Fields, f => f.Name == "Status" && f.Value == "Ready");

        Assert.Contains(snapshot.Relations, r => r.ParentIssueNumber == 1 && r.ChildIssueNumber == 2 && r.Source == "Native");
        Assert.Contains(snapshot.Relations, r => r.ParentIssueNumber == 1 && r.ChildIssueNumber == 2 && r.Source == "BodyMirror");

        var pullRequest = Assert.Single(snapshot.PullRequests);
        Assert.Equal(7, pullRequest.Number);
        Assert.True(pullRequest.HasProjectAssignment);
        Assert.Contains(2, pullRequest.LinkedIssueNumbers);
    }
}
