using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Services;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Services;

public sealed class GitHubPullRequestServiceTests
{
    private static readonly GitHubRepositoryRef Repository = new("org", "repo");

    [Fact]
    public async Task GetPullRequestAsync_AllowsMilestoneWithoutState_AndMissingClosingIssues()
    {
        var graphQl = new FakeGraphQlClient();
        graphQl.SetupQuery("PullRequestByNumber", """
{
  "repository": {
    "pullRequest": {
      "id": "PR_1",
      "number": 42,
      "title": "Test PR",
      "body": "## Summary\n\nTest",
      "state": "OPEN",
      "createdAt": "2026-06-04T00:00:00Z",
      "updatedAt": "2026-06-04T00:00:00Z",
      "author": { "login": "tester" },
      "milestone": { "title": "M4 - SaaS Hardening" },
      "labels": { "nodes": [] },
      "projectItems": { "nodes": [] }
    }
  }
}
""");

        var service = new GitHubPullRequestService(graphQl, new GitHubProcessGuardService(), new FakeRestClient());

        var result = await service.GetPullRequestAsync(Repository, 42, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("M4 - SaaS Hardening", result.Value!.Milestone?.Title);
        Assert.Empty(result.Value.ClosingIssues);
    }
}
