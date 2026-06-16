using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Cli.Commands;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

[Collection("ConsoleCapture")]
public sealed class IssueReadCommandTests
{
    [Fact]
    public async Task ExecuteAsync_ReturnsJsonWithIssueFields_WhenFound()
    {
        var provider = BuildProvider(new StubIssueService(found: true, issueNumber: 42, title: "My Issue", state: "OPEN"));
        var args = new[] { "issue", "read", "--issue", "42" };

        var result = await CaptureAsync(() => IssueReadCommand.ExecuteAsync(provider, args));

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("\"number\": 42", result.Stdout);
        Assert.Contains("\"title\": \"My Issue\"", result.Stdout);
        Assert.Contains("\"state\": \"open\"", result.Stdout);
    }

    [Fact]
    public async Task ExecuteAsync_Returns2_WhenIssueNotFound()
    {
        var provider = BuildProvider(new StubIssueService(found: false, issueNumber: 99, title: "", state: ""));
        var args = new[] { "issue", "read", "--issue", "99" };

        var result = await CaptureAsync(() => IssueReadCommand.ExecuteAsync(provider, args));

        Assert.Equal(2, result.ExitCode);
    }

    [Fact]
    public async Task ExecuteAsync_Returns1_WhenIssueFlagMissing()
    {
        var provider = BuildProvider(new StubIssueService(found: true, issueNumber: 1, title: "x", state: "OPEN"));
        var args = new[] { "issue", "read" };

        var result = await CaptureAsync(() => IssueReadCommand.ExecuteAsync(provider, args));

        Assert.Equal(1, result.ExitCode);
    }

    private static IServiceProvider BuildProvider(IGitHubIssueService issueService)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new FlowOSGitHubConfig
        {
            Repository = new RepositoryConfig { Owner = "org", Name = "repo" }
        });
        services.AddSingleton(issueService);
        return services.BuildServiceProvider();
    }

    private sealed record CaptureResult(int ExitCode, string Stdout);

    private static async Task<CaptureResult> CaptureAsync(Func<Task<int>> action)
    {
        var original = Console.Out;
        var errOriginal = Console.Error;
        await using var writer = new System.IO.StringWriter();
        await using var errWriter = new System.IO.StringWriter();
        Console.SetOut(writer);
        Console.SetError(errWriter);
        try
        {
            var code = await action();
            return new CaptureResult(code, writer.ToString());
        }
        finally
        {
            Console.SetOut(original);
            Console.SetError(errOriginal);
        }
    }

    private sealed class StubIssueService : IGitHubIssueService
    {
        private readonly bool _found;
        private readonly int _issueNumber;
        private readonly string _title;
        private readonly string _state;

        public StubIssueService(bool found, int issueNumber, string title, string state)
        {
            _found = found;
            _issueNumber = issueNumber;
            _title = title;
            _state = state;
        }

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
        {
            if (!_found)
                return Task.FromResult(Result<GitHubIssueDetails>.Failure("Could not resolve to a node with type 'Issue'"));

            var issue = new GitHubIssueDetails(_issueNumber, new GitHubNodeId($"issue-{_issueNumber}"), _title, "body", _state,
                Array.Empty<GitHubLabelInfo>(), Milestone: null, Array.Empty<string>(), repository,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, Author: null, Array.Empty<GitHubProjectItemInfo>());
            return Task.FromResult(Result<GitHubIssueDetails>.Success(issue));
        }

        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef r, string t, string b, IEnumerable<string>? l, string? m, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId id, string body, bool dryRun, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> AddLabelsAsync(GitHubRepositoryRef r, GitHubNodeId id, IEnumerable<string> labels, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> SetMilestoneAsync(GitHubNodeId id, GitHubRepositoryRef r, string m, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef r, string l, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef r, int n, string l, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef r, int n, string b, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef r, long id, string b, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef r, int n, string m, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef r, int n, CancellationToken ct) => throw new NotSupportedException();
    }
}
