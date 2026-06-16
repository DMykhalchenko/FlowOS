using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Cli.Commands;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Process;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

[Collection("ConsoleCapture")]
public sealed class IssueCreateCommandTests
{
    private static string[] MakeArgs(params string[] extra)
    {
        var base_ = new[] { "issue", "create", "--title", "My Task", "--label", "type:task", "--label", "priority:P2", "--label", "domain:tooling", "--milestone", "M5 - Practitioner Platform", "--no-related-docs" };
        var result = new string[base_.Length + extra.Length];
        base_.CopyTo(result, 0);
        extra.CopyTo(result, base_.Length);
        return result;
    }

    [Fact]
    public async Task DryRun_PrintsComposedBody()
    {
        var provider = BuildProvider(new StubIssueService(101), new StubRelationService());
        var args = MakeArgs("--body", "## Summary\nDo things.", "--dry-run");

        var result = await CaptureAsync(() => IssueCreateCommand.ExecuteAsync(provider, args));

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("--- composed body ---", result.Stdout);
        Assert.Contains("Do things.", result.Stdout);
        Assert.Contains("--- end body ---", result.Stdout);
    }

    [Fact]
    public async Task DryRun_WithParent_PrintsParentPreview()
    {
        var provider = BuildProvider(new StubIssueService(101), new StubRelationService());
        var args = MakeArgs("--parent", "50", "--dry-run");

        var result = await CaptureAsync(() => IssueCreateCommand.ExecuteAsync(provider, args));

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("#50", result.Stdout);
        Assert.Contains("relation ensure", result.Stdout, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Create_WithParent_EnsuresRelationAfterCreation()
    {
        var relationService = new StubRelationService();
        var provider = BuildProvider(new StubIssueService(101), relationService);
        var args = MakeArgs("--parent", "50", "--confirm");

        var result = await CaptureAsync(() => IssueCreateCommand.ExecuteAsync(provider, args));

        Assert.Equal(0, result.ExitCode);
        Assert.True(relationService.EnsureCalled, "EnsureParentRelationAsync must be called when --parent is provided.");
        Assert.Equal(50, relationService.LastParent);
        Assert.Equal(101, relationService.LastChild);
    }

    [Fact]
    public async Task Create_WithoutParent_DoesNotCallRelationService()
    {
        var relationService = new StubRelationService();
        var provider = BuildProvider(new StubIssueService(101), relationService);
        var args = MakeArgs("--confirm");

        await CaptureAsync(() => IssueCreateCommand.ExecuteAsync(provider, args));

        Assert.False(relationService.EnsureCalled);
    }

    [Fact]
    public async Task Create_WithRelatedIssue_InjectsRelatedIssuesSection()
    {
        var issueService = new StubIssueService(200);
        var provider = BuildProvider(issueService, new StubRelationService());
        var args = MakeArgs("--related-issue", "#42", "--confirm");

        await CaptureAsync(() => IssueCreateCommand.ExecuteAsync(provider, args));

        Assert.Contains("Related: #42", issueService.LastBody);
    }

    private static IServiceProvider BuildProvider(IGitHubIssueService issueService, IGitHubRelationService relationService)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new FlowOSGitHubConfig
        {
            Repository = new RepositoryConfig { Owner = "org", Name = "repo" }
        });
        services.AddSingleton(issueService);
        services.AddSingleton(relationService);
        services.AddSingleton<CreateIssueOperation>();
        return services.BuildServiceProvider();
    }

    private sealed record CaptureResult(int ExitCode, string Stdout);

    private static async Task<CaptureResult> CaptureAsync(Func<Task<int>> action)
    {
        var original = Console.Out;
        await using var writer = new System.IO.StringWriter();
        Console.SetOut(writer);
        try
        {
            var code = await action();
            return new CaptureResult(code, writer.ToString());
        }
        finally
        {
            Console.SetOut(original);
        }
    }

    private sealed class StubIssueService : IGitHubIssueService
    {
        private readonly int _number;
        public string LastBody { get; private set; } = string.Empty;

        public StubIssueService(int number) => _number = number;

        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef repository, string title, string body, IEnumerable<string>? labels, string? milestoneTitle, CancellationToken cancellationToken)
        {
            LastBody = body;
            var issue = new GitHubIssueDetails(_number, new GitHubNodeId($"issue-{_number}"), title, body, "OPEN",
                Array.Empty<GitHubLabelInfo>(), Milestone: null, Array.Empty<string>(), repository,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, Author: null, Array.Empty<GitHubProjectItemInfo>());
            return Task.FromResult(Result<GitHubIssueDetails>.Success(issue));
        }

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef r, int n, CancellationToken ct) => throw new NotSupportedException();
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

    private sealed class StubRelationService : IGitHubRelationService
    {
        public bool EnsureCalled { get; private set; }
        public int LastParent { get; private set; }
        public int LastChild { get; private set; }

        public Task<Result<RelationPatchResult>> EnsureParentRelationAsync(GitHubRepositoryRef repository, int parentIssueNumber, int childIssueNumber, GitHubRelationMode mode, bool dryRun, CancellationToken cancellationToken)
        {
            EnsureCalled = true;
            LastParent = parentIssueNumber;
            LastChild = childIssueNumber;
            var patch = new RelationPatchResult(IsSuccess: true, UpdatedBody: string.Empty, PatchDescription: $"Appended relation line: Parent relation: #{parentIssueNumber}", Violations: Array.Empty<string>(), RequiresManualVerification: false);
            return Task.FromResult(Result<RelationPatchResult>.Success(patch));
        }

        public Task<Result<FlowOSRelationAuditReport>> AuditRelationsAsync(IReadOnlyDictionary<int, int> backlogMap, GitHubRepositoryRef defaultRepository, GitHubRelationMode mode, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
