using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class GitHubLabelServiceTests
{
    private static readonly GitHubRepositoryRef Repo = new("org", "repo");

    private static string LabelsJson(params (string name, string color, string id)[] labels)
    {
        var nodes = string.Join(",", labels.Select(l => $@"{{""name"":""{l.name}"",""color"":""{l.color}"",""description"":null,""id"":""{l.id}""}}"));
        return $@"{{""repository"":{{""labels"":{{""nodes"":[{nodes}]}}}}}}";
    }

    [Fact]
    public async Task ListLabelsAsync_MapsGraphQlResponseCorrectly()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("Labels", LabelsJson(("bug", "d73a4a", "lbl-1"), ("feature", "0075ca", "lbl-2")));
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
    public async Task EnsureLabelsExistAsync_CreatesLabel_WhenMissing()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("Labels", LabelsJson(("existing", "aaaaaa", "lbl-0")));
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
        graphQl.SetupQuery("Labels", LabelsJson(("bug", "d73a4a", "lbl-1")));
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
        graphQl.SetupQuery("Labels", LabelsJson(("bug", "d73a4a", "lbl-1")));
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
        graphQl.SetupQuery("Labels", LabelsJson(("bug", "d73a4a", "lbl-1"), ("mystery", "000000", "lbl-2")));
        var service = new GitHubLabelService(graphQl, new FakeRestClient());

        var result = await service.DetectUnknownLabelsAsync(Repo, new[] { "bug" }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!, l => l.Name == "mystery");
    }
}
