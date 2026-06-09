using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class GitHubLabelServiceTests
{
    private static readonly GitHubRepositoryRef Repo = new("org", "repo");

    private static string LabelsJson(bool hasNextPage, string? endCursor, params (string name, string color, string id)[] labels)
    {
        var nodes = string.Join(",", labels.Select(l => $@"{{""name"":""{l.name}"",""color"":""{l.color}"",""description"":null,""id"":""{l.id}""}}"));
        var cursor = endCursor is not null ? $@"""{endCursor}""" : "null";
        return $@"{{""repository"":{{""labels"":{{""pageInfo"":{{""hasNextPage"":{hasNextPage.ToString().ToLower()},""endCursor"":{cursor}}},""nodes"":[{nodes}]}}}}}}";
    }

    [Fact]
    public async Task ListLabelsAsync_MapsGraphQlResponseCorrectly()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("Labels", LabelsJson(false, null, ("bug", "d73a4a", "lbl-1"), ("feature", "0075ca", "lbl-2")));
        var service = new GitHubLabelService(graphQl, new FakeRestClient());

        var result = await service.ListLabelsAsync(Repo, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal("bug", result.Value[0].Name);
        Assert.Equal("d73a4a", result.Value[0].Color);
        Assert.Equal("lbl-1", result.Value[0].Id);
        Assert.Equal("feature", result.Value[1].Name);
    }

    [Fact]
    public async Task ListLabelsAsync_PaginatesUntilLastPage_ReturnsAllLabels()
    {
        var graphQl = new FakeGraphQlClient();
        var page1 = LabelsJson(true, "cursor-abc", ("label-a", "111111", "lbl-a"), ("label-b", "222222", "lbl-b"));
        var page2 = LabelsJson(false, null, ("label-c", "333333", "lbl-c"));

        graphQl.SetupQuery("Labels", vars =>
        {
            var json = System.Text.Json.JsonSerializer.Serialize(vars);
            return json.Contains("cursor-abc")
                ? FakeGraphQlClient.BuildResponsePublic(page2)
                : FakeGraphQlClient.BuildResponsePublic(page1);
        });

        var service = new GitHubLabelService(graphQl, new FakeRestClient());
        var result = await service.ListLabelsAsync(Repo, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value!.Count);
        Assert.Equal(2, graphQl.QueryCalls.Count(c => c.OperationName == "Labels"));
        Assert.Contains(result.Value, l => l.Name == "label-a");
        Assert.Contains(result.Value, l => l.Name == "label-b");
        Assert.Contains(result.Value, l => l.Name == "label-c");
    }

    [Fact]
    public async Task EnsureLabelsExistAsync_CreatesLabel_WhenMissing()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("Labels", LabelsJson(false, null, ("existing", "aaaaaa", "lbl-0")));
        var rest = new FakeRestClient();
        var service = new GitHubLabelService(graphQl, rest);

        var newLabel = new GitHubLabelInfo("new-label", "ff0000", "A new label");
        var result = await service.EnsureLabelsExistAsync(Repo, new[] { newLabel }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(rest.EnsuredLabels, e => e.Label.Name == "new-label");
    }

    [Fact]
    public async Task EnsureLabelsExistAsync_DoesNotCreateLabel_WhenAlreadyPresent()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("Labels", LabelsJson(false, null, ("bug", "d73a4a", "lbl-1")));
        var rest = new FakeRestClient();
        var service = new GitHubLabelService(graphQl, rest);

        var result = await service.EnsureLabelsExistAsync(Repo, new[] { new GitHubLabelInfo("bug", "d73a4a", null) }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(rest.EnsuredLabels);
    }

    [Fact]
    public async Task ApplyLabelsAsync_SendsMutation_WithResolvedLabelIds()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("Labels", LabelsJson(false, null, ("bug", "d73a4a", "lbl-1")));
        graphQl.SetupMutation("AddLabelsToIssue", @"{""addLabelsToLabelable"":{""clientMutationId"":null}}");
        var service = new GitHubLabelService(graphQl, new FakeRestClient());

        var result = await service.ApplyLabelsAsync(Repo, new("issue-node-1"), new[] { "bug" }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(graphQl.MutationCalls, c => c.OperationName == "AddLabelsToIssue");
    }

    [Fact]
    public async Task ApplyLabelsAsync_Succeeds_WhenNoLabelsRequested()
    {
        var graphQl = new FakeGraphQlClient();
        var service = new GitHubLabelService(graphQl, new FakeRestClient());

        var result = await service.ApplyLabelsAsync(Repo, new("issue-node-1"), Array.Empty<string>(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(graphQl.MutationCalls);
    }

    [Fact]
    public async Task DetectUnknownLabelsAsync_ReturnsLabels_NotInConfiguredSet()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("Labels", LabelsJson(false, null, ("bug", "d73a4a", "lbl-1"), ("mystery", "000000", "lbl-2")));
        var service = new GitHubLabelService(graphQl, new FakeRestClient());

        var result = await service.DetectUnknownLabelsAsync(Repo, new[] { "bug" }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!, l => l.Name == "mystery");
    }
}
