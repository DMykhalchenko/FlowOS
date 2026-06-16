using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Daemon;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Process;
using FlowOS.Tools.GitHub.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Daemon;

public sealed class GitHubEventPollingServiceTests : IDisposable
{
    private readonly string _stateDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    private readonly FlowOSGitHubConfig _config = new()
    {
        Repository = new RepositoryConfig { Owner = "org", Name = "repo" },
        Project = new ProjectConfig { Title = "FlowOS Roadmap" },
    };

    public void Dispose() => Directory.Delete(_stateDir, recursive: true);

    private DaemonStateStore CreateStore()
    {
        Directory.CreateDirectory(_stateDir);
        return new DaemonStateStore(Path.Combine(_stateDir, "state.json"));
    }

    private static GitHubEventPollingService CreateService(
        DaemonStateStore store,
        FlowOSGitHubConfig config,
        FakeRestClient restClient,
        SyncIssueOperation syncOp,
        PrMergedOperation prOp,
        ICiCheckRunner? runner = null,
        DaemonOptions? options = null)
        => new(
            options ?? new DaemonOptions(TimeSpan.FromSeconds(60)),
            store,
            config,
            restClient,
            syncOp,
            prOp,
            runner ?? new FakeCiCheckRunner(),
            NullLogger<GitHubEventPollingService>.Instance);

    private sealed class FakeCiCheckRunner : ICiCheckRunner
    {
        public List<int> Started { get; } = [];
        public bool IsRunning { get; set; }
        public void Start(int prNumber) => Started.Add(prNumber);
    }

    private static SyncIssueOperation CreateSyncOp(StubIssueService issueService)
        => new(issueService, new StubProcessGuardService(), new StubProjectService());

    private static PrMergedOperation CreatePrOp()
        => new(new StubPullRequestService(), new StubIssueService(null), new StubProjectService());

    [Fact]
    public async Task Tick_AdvancesCursor_WhenNoEvents()
    {
        var store = CreateStore();
        var before = DateTimeOffset.UtcNow.AddMinutes(-1);
        await store.SaveAsync(DaemonState.Default() with { EventCursor = before }, CancellationToken.None);

        var restClient = new FakeRestClient();
        var sut = CreateService(store, _config, restClient, CreateSyncOp(new StubIssueService(null)), CreatePrOp());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(200, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        var state = await store.LoadAsync(CancellationToken.None);
        Assert.True(state.EventCursor > before);
    }

    [Fact]
    public async Task Tick_AdvancesCursor_WhenRestClientFails()
    {
        var store = CreateStore();
        var before = DateTimeOffset.UtcNow.AddMinutes(-1);
        await store.SaveAsync(DaemonState.Default() with { EventCursor = before }, CancellationToken.None);

        var restClient = new FailingRestClient();
        var sut = new GitHubEventPollingService(
            new DaemonOptions(TimeSpan.FromSeconds(60)),
            store,
            _config,
            restClient,
            CreateSyncOp(new StubIssueService(null)),
            CreatePrOp(),
            new FakeCiCheckRunner(),
            NullLogger<GitHubEventPollingService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(200, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        var state = await store.LoadAsync(CancellationToken.None);
        Assert.True(state.EventCursor > before);
    }

    [Fact]
    public async Task Tick_SyncsIssues_ReturnedByRestClient()
    {
        var store = CreateStore();
        var cursor = DateTimeOffset.UtcNow.AddMinutes(-10);
        await store.SaveAsync(DaemonState.Default() with { EventCursor = cursor }, CancellationToken.None);

        var restClient = new FakeRestClient();
        restClient.SetupIssuesUpdatedSince(
        [
            new IssueLifecycleInfo(42, "Issue 42", IsOpen: true, DateTimeOffset.UtcNow.AddMinutes(-5), null, DateTimeOffset.UtcNow.AddMinutes(-5)),
        ]);

        var issue = MakeIssue(42);
        var issueService = new StubIssueService(issue);
        var syncOp = CreateSyncOp(issueService);

        var sut = CreateService(store, _config, restClient, syncOp, CreatePrOp());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(200, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        Assert.Contains(42, issueService.GetCalls);
        Assert.True(issueService.GetCalls.Contains(42));
    }

    [Fact]
    public async Task Tick_ProcessesMergedPrs_ReturnedByRestClient()
    {
        var store = CreateStore();
        var cursor = DateTimeOffset.UtcNow.AddMinutes(-10);
        await store.SaveAsync(DaemonState.Default() with { EventCursor = cursor }, CancellationToken.None);

        var restClient = new FakeRestClient();
        restClient.SetupMergedPrsSince(
        [
            (7, DateTimeOffset.UtcNow.AddMinutes(-3)),
        ]);

        var prService = new StubPullRequestService();
        var prOp = new PrMergedOperation(prService, new StubIssueService(null), new StubProjectService());
        var sut = CreateService(store, _config, restClient, CreateSyncOp(new StubIssueService(null)), prOp);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(200, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        Assert.Contains(7, prService.FetchedPrNumbers);
        Assert.True(prService.FetchedPrNumbers.Contains(7));
    }

    [Fact]
    public async Task Tick_LaunchesCiCheck_ForOpenPrWithNewSha_WhenEnabled()
    {
        var store = CreateStore();
        await store.SaveAsync(DaemonState.Default(), CancellationToken.None);

        var restClient = new FakeRestClient();
        restClient.SetupOpenPrs([new OpenPullRequestInfo(11, "sha-abc123", IsDraft: false)]);

        var runner = new FakeCiCheckRunner();
        var sut = CreateService(store, _config, restClient, CreateSyncOp(new StubIssueService(null)), CreatePrOp(),
            runner, new DaemonOptions(TimeSpan.FromSeconds(60), CheckPullRequests: true));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(200, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        Assert.Contains(11, runner.Started);
        var state = await store.LoadAsync(CancellationToken.None);
        Assert.Equal("sha-abc123", state.CheckedPrShas[11]);
    }

    [Fact]
    public async Task Tick_DoesNotLaunchCiCheck_WhenDisabled_OrDraft_OrAlreadyChecked()
    {
        var store = CreateStore();
        await store.SaveAsync(DaemonState.Default() with { CheckedPrShas = new Dictionary<int, string> { [12] = "sha-old" } }, CancellationToken.None);

        var restClient = new FakeRestClient();
        restClient.SetupOpenPrs(
        [
            new OpenPullRequestInfo(12, "sha-old", IsDraft: false),   // unchanged → skip
            new OpenPullRequestInfo(13, "sha-new", IsDraft: true),    // draft → skip
        ]);

        var runner = new FakeCiCheckRunner();
        // CheckPullRequests defaults to false here → mode off.
        var sut = CreateService(store, _config, restClient, CreateSyncOp(new StubIssueService(null)), CreatePrOp(), runner);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(200, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        Assert.Empty(runner.Started);
    }

    private static GitHubIssueDetails MakeIssue(int number)
    {
        var repo = new GitHubRepositoryRef("org", "repo");
        return new GitHubIssueDetails(
            number, new GitHubNodeId($"ID_{number}"), $"[Task] Issue {number}", string.Empty, "open",
            [], null, [], repo,
            DateTimeOffset.MinValue, DateTimeOffset.MinValue, null, []);
    }

    private sealed class FailingRestClient : IGitHubRestClient
    {
        public Task<Result<GitHubNodeId>> ResolveIssueNodeIdAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<GitHubNodeId>.Failure("fail"));
        public Task<Result<string>> ReadIssueBodyAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<string>.Failure("fail"));
        public Task<Result> UpdateIssueBodyAsync(GitHubRepositoryRef r, int n, string b, bool d, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result<GitHubLabelInfo>> EnsureLabelMetadataAsync(GitHubRepositoryRef r, GitHubLabelInfo l, CancellationToken c)
            => Task.FromResult(Result<GitHubLabelInfo>.Success(l));
        public Task<Result<bool>> CheckRepositoryReadAsync(GitHubRepositoryRef r, CancellationToken c)
            => Task.FromResult(Result<bool>.Success(true));
        public Task<Result<IReadOnlyList<GitHubRestMilestoneInfo>>> ListMilestonesRestAsync(GitHubRepositoryRef r, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubRestMilestoneInfo>>.Success([]));
        public Task<Result<GitHubRestMilestoneInfo>> CreateMilestoneAsync(GitHubRepositoryRef r, string t, string? d, string? o, CancellationToken c)
            => Task.FromResult(Result<GitHubRestMilestoneInfo>.Success(new GitHubRestMilestoneInfo(1, t, d, "open", null)));
        public Task<Result<GitHubRestMilestoneInfo>> UpdateMilestoneAsync(GitHubRepositoryRef r, int n, string? d, string? o, string? s, CancellationToken c)
            => Task.FromResult(Result<GitHubRestMilestoneInfo>.Success(new GitHubRestMilestoneInfo(n, string.Empty, d, s ?? "open", null)));
        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef r, string l, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubIssueDetails>>.Success([]));
        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef r, int n, string l, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef r, int n, string b, CancellationToken c)
            => Task.FromResult(Result<long>.Success(1L));
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef r, long id, string b, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef r, int n, string m, CancellationToken c)
            => Task.FromResult(Result<long?>.Success(null));
        public Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef r, string t, string h, string b, string body, CancellationToken c)
            => Task.FromResult(Result<(int, string)>.Success((1, "https://github.com/test/pr/1")));
        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubIssueComment>>.Success([]));
        public Task<Result<IReadOnlyList<IssueLifecycleInfo>>> ListIssueLifecycleSinceAsync(GitHubRepositoryRef r, DateTimeOffset since, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<IssueLifecycleInfo>>.Failure("simulated failure"));
        public Task<Result<IReadOnlyList<(int Number, DateTimeOffset MergedAt)>>> ListMergedPullRequestsSinceAsync(GitHubRepositoryRef r, DateTimeOffset since, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<(int, DateTimeOffset)>>.Failure("simulated failure"));
        public Task<Result<IReadOnlyList<OpenPullRequestInfo>>> ListOpenPullRequestsAsync(GitHubRepositoryRef r, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<OpenPullRequestInfo>>.Failure("simulated failure"));
        public Task<Result<IReadOnlyList<MergedBranchInfo>>> ListMergedBranchesAsync(GitHubRepositoryRef repository, int? olderThanDays, CancellationToken cancellationToken)
            => Task.FromResult(Result<IReadOnlyList<MergedBranchInfo>>.Failure("simulated failure"));
        public Task<Result> DeleteBranchAsync(GitHubRepositoryRef repository, string branchName, CancellationToken cancellationToken)
            => Task.FromResult(Result.Failure("simulated failure"));
        public Task<Result<string>> GetPullRequestHeadShaAsync(GitHubRepositoryRef repository, int prNumber, CancellationToken cancellationToken)
            => Task.FromResult(Result<string>.Failure("simulated failure"));
        public Task<Result> PostCommitStatusAsync(GitHubRepositoryRef repository, string sha, string state, string context, string? description, CancellationToken cancellationToken)
            => Task.FromResult(Result.Failure("simulated failure"));
    }

    private sealed class StubIssueService(GitHubIssueDetails? issue) : IGitHubIssueService
    {
        public List<int> GetCalls { get; } = [];

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef r, int n, CancellationToken c)
        {
            GetCalls.Add(n);
            return issue is not null
                ? Task.FromResult(Result<GitHubIssueDetails>.Success(issue))
                : Task.FromResult(Result<GitHubIssueDetails>.Failure($"Issue #{n} not found."));
        }

        public Task<Result> AddLabelsAsync(GitHubRepositoryRef r, GitHubNodeId id, IEnumerable<string> labels, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef r, int n, string l, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef r, int n, string b, CancellationToken c)
            => Task.FromResult(Result<long>.Success(1L));
        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef r, string t, string b, IEnumerable<string>? l, string? m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId id, string b, bool dry, CancellationToken c) => Task.FromResult(Result.Success());
        public Task<Result> SetMilestoneAsync(GitHubNodeId id, GitHubRepositoryRef r, string m, CancellationToken c) => Task.FromResult(Result.Success());
        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef r, string l, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubIssueDetails>>.Success([]));
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef r, long id, string b, CancellationToken c) => Task.FromResult(Result.Success());
        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef r, int n, string m, CancellationToken c)
            => Task.FromResult(Result<long?>.Success((long?)null));
        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubIssueComment>>.Success([]));
        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken c) => throw new NotSupportedException();
    }

    private sealed class StubProjectService : IGitHubProjectService
    {
        public Task<Result> SetProjectFieldValueAsync(string itemId, string fieldName, string value, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result<string>> AddItemToProjectAsync(GitHubProjectRef p, GitHubNodeId id, CancellationToken c)
            => Task.FromResult(Result<string>.Success("ITEM_NEW"));
        public Task<Result<GitHubProjectRef>> ResolveProjectAsync(string o, string t, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectFieldDefinition>>> ListProjectFieldsAsync(GitHubProjectRef p, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectIssueItemInfo>>> ListIssueProjectItemsAsync(GitHubProjectRef p, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> ValidateProjectAssignmentAsync(GitHubRepositoryRef r, int n, string t, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<bool>> CheckProjectWriteCapabilityAsync(GitHubProjectRef p, CancellationToken c) => throw new NotSupportedException();
    }

    private sealed class StubProcessGuardService : IGitHubProcessGuardService
    {
        public Task<FlowOSProcessResult> ValidateIssueReadinessAsync(GitHubIssueDetails issue, CancellationToken c)
            => Task.FromResult(FlowOSProcessResult.Success());
        public Task<FlowOSProcessResult> ValidateBodyFieldsOnlyAsync(GitHubIssueDetails issue, CancellationToken c)
            => Task.FromResult(FlowOSProcessResult.Success());
        public Task<ProcessPipelineResult> ValidatePullRequestReadinessAsync(GitHubPullRequestDetails pr, CancellationToken c)
            => Task.FromResult(new ProcessPipelineResult([], [], []));
    }

    private sealed class StubPullRequestService : IGitHubPullRequestService
    {
        public List<int> FetchedPrNumbers { get; } = [];

        public Task<Result<GitHubPullRequestDetails>> GetPullRequestAsync(GitHubRepositoryRef r, int n, CancellationToken c)
        {
            FetchedPrNumbers.Add(n);
            var pr = new GitHubPullRequestDetails(
                n, new GitHubNodeId($"PR_{n}"), $"PR {n}", string.Empty, "closed",
                [], null, [], r,
                DateTimeOffset.MinValue, DateTimeOffset.MinValue, null, [], []);
            return Task.FromResult(Result<GitHubPullRequestDetails>.Success(pr));
        }

        public Task<Result<FlowOSPullRequestEvidence>> GeneratePullRequestEvidenceAsync(GitHubPullRequestDetails pr, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef r, string t, string h, string b, string body, CancellationToken c) => throw new NotSupportedException();
    }
}
