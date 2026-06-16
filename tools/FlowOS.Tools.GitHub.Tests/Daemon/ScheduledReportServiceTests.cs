using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Daemon;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Health.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Process;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Daemon;

public sealed class ScheduledReportServiceTests : IDisposable
{
    private readonly string _stateDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    private readonly FlowOSGitHubConfig _config = new()
    {
        Repository = new RepositoryConfig { Owner = "org", Name = "repo" },
        Project = new ProjectConfig { Title = "FlowOS Roadmap" },
    };

    public void Dispose()
    {
        if (Directory.Exists(_stateDir))
            Directory.Delete(_stateDir, recursive: true);
    }

    private DaemonStateStore CreateStore()
    {
        Directory.CreateDirectory(_stateDir);
        return new DaemonStateStore(Path.Combine(_stateDir, "state.json"));
    }

    private ScheduledReportService CreateService(DaemonStateStore store)
        => new(
            store,
            _config,
            CreateBulkSyncOp(),
            CreateExportOp(),
            new GenerateProjectHealthReportOperation(),
            new EvaluateIterationCandidatesOperation(),
            NullLogger<ScheduledReportService>.Instance);

    private static BulkSyncOperation CreateBulkSyncOp()
        => new(new StubIssueService(), new StubProjectService(), CreateSyncIssueOp());

    private static SyncIssueOperation CreateSyncIssueOp()
        => new(new StubIssueService(), new StubProcessGuardService(), new StubProjectService());

    private static ExportGitHubStateOperation CreateExportOp()
        => new(new StubGraphQlClient(), new StubLabelService(), new StubMilestoneService());

    [Fact]
    public async Task DailyTask_FiresWhenLastBacklogSyncIsNull()
    {
        var store = CreateStore();
        await store.SaveAsync(DaemonState.Default() with { LastBacklogSync = null, LastHealthReport = DateTimeOffset.UtcNow }, CancellationToken.None);

        var sut = CreateService(store);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(1000, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        var state = await store.LoadAsync(CancellationToken.None);
        Assert.NotNull(state.LastBacklogSync);
    }

    [Fact]
    public async Task DailyTask_DoesNotFireWhenRecentlyRun()
    {
        var store = CreateStore();
        var recentRun = DateTimeOffset.UtcNow.AddHours(-1);
        await store.SaveAsync(DaemonState.Default() with
        {
            LastBacklogSync = recentRun,
            LastHealthReport = DateTimeOffset.UtcNow,
        }, CancellationToken.None);

        var sut = CreateService(store);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(1000, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        var state = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(recentRun, state.LastBacklogSync);
    }

    [Fact]
    public async Task WeeklyTask_FiresWhenLastHealthReportIsNull()
    {
        var store = CreateStore();
        var recentSync = DateTimeOffset.UtcNow.AddHours(-1);
        await store.SaveAsync(DaemonState.Default() with
        {
            LastBacklogSync = recentSync,
            LastStateExport = recentSync,
            LastHealthReport = null,
        }, CancellationToken.None);

        var sut = CreateService(store);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(1000, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        var state = await store.LoadAsync(CancellationToken.None);
        Assert.NotNull(state.LastHealthReport);
    }

    [Fact]
    public async Task WeeklyTask_DoesNotFireWhenRecentlyRun()
    {
        var store = CreateStore();
        var recentRun = DateTimeOffset.UtcNow.AddHours(-1);
        await store.SaveAsync(DaemonState.Default() with
        {
            LastBacklogSync = recentRun,
            LastHealthReport = recentRun,
        }, CancellationToken.None);

        var sut = CreateService(store);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(1000, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        var state = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(recentRun, state.LastHealthReport);
    }

    [Fact]
    public async Task DailyTaskFailure_DoesNotPreventStateAdvancement()
    {
        var store = CreateStore();
        await store.SaveAsync(DaemonState.Default() with
        {
            LastBacklogSync = null,
            LastHealthReport = DateTimeOffset.UtcNow,
        }, CancellationToken.None);

        // BulkSyncOperation will fail because StubIssueService.ListAllIssueNumbersAsync throws
        var failingSync = new BulkSyncOperation(new FailingIssueService(), new StubProjectService(), CreateSyncIssueOp());
        var sut = new ScheduledReportService(
            store, _config,
            failingSync,
            CreateExportOp(),
            new GenerateProjectHealthReportOperation(),
            new EvaluateIterationCandidatesOperation(),
            NullLogger<ScheduledReportService>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(1000, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        // State should still advance despite sync failure
        var state = await store.LoadAsync(CancellationToken.None);
        Assert.NotNull(state.LastBacklogSync);
    }

    [Fact]
    public async Task WeeklyTaskFailure_DoesNotPreventStateAdvancement()
    {
        var store = CreateStore();
        var recentSync = DateTimeOffset.UtcNow.AddHours(-1);
        await store.SaveAsync(DaemonState.Default() with
        {
            LastBacklogSync = recentSync,
            LastStateExport = recentSync,
            LastHealthReport = null,
        }, CancellationToken.None);

        // Health report fails (no snapshot file on disk)
        var sut = CreateService(store);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(1000, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        // State should still advance even if health report tasks find no snapshot
        var state = await store.LoadAsync(CancellationToken.None);
        Assert.NotNull(state.LastHealthReport);
    }

    [Fact]
    public async Task HealthSummary_FiresWhenLastHealthSummaryIsNull()
    {
        var store = CreateStore();
        var recentRun = DateTimeOffset.UtcNow.AddHours(-1);
        await store.SaveAsync(DaemonState.Default() with
        {
            LastBacklogSync = recentRun,
            LastStateExport = recentRun,
            LastHealthReport = recentRun,
            LastHealthSummary = null,
        }, CancellationToken.None);

        var sut = CreateService(store);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(1000, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        var state = await store.LoadAsync(CancellationToken.None);
        Assert.NotNull(state.LastHealthSummary);
    }

    [Fact]
    public async Task HealthSummary_DoesNotFireWhenRecentlyRun()
    {
        var store = CreateStore();
        var recentRun = DateTimeOffset.UtcNow.AddHours(-1);
        await store.SaveAsync(DaemonState.Default() with
        {
            LastBacklogSync = recentRun,
            LastHealthReport = recentRun,
            LastHealthSummary = recentRun,
        }, CancellationToken.None);

        var sut = CreateService(store);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _ = sut.StartAsync(cts.Token);
        await Task.Delay(1000, CancellationToken.None);
        await sut.StopAsync(CancellationToken.None);

        var state = await store.LoadAsync(CancellationToken.None);
        Assert.Equal(recentRun, state.LastHealthSummary);
    }

    private sealed class StubIssueService : IGitHubIssueService
    {
        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<GitHubIssueDetails>.Failure("not found"));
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
        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<int>>.Success([]));
    }

    private sealed class FailingIssueService : IGitHubIssueService
    {
        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<int>>.Failure("simulated failure"));
        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef r, int n, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddLabelsAsync(GitHubRepositoryRef r, GitHubNodeId id, IEnumerable<string> labels, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef r, int n, string l, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef r, int n, string b, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef r, string t, string b, IEnumerable<string>? l, string? m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId id, string b, bool dry, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> SetMilestoneAsync(GitHubNodeId id, GitHubRepositoryRef r, string m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef r, string l, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef r, long id, string b, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef r, int n, string m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef r, int n, CancellationToken c) => throw new NotSupportedException();
    }

    private sealed class StubProjectService : IGitHubProjectService
    {
        public Task<Result> SetProjectFieldValueAsync(string itemId, string fieldName, string value, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result<string>> AddItemToProjectAsync(GitHubProjectRef p, GitHubNodeId id, CancellationToken c)
            => Task.FromResult(Result<string>.Success("ITEM_NEW"));
        public Task<Result<GitHubProjectRef>> ResolveProjectAsync(string o, string t, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectFieldDefinition>>> ListProjectFieldsAsync(GitHubProjectRef p, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectIssueItemInfo>>> ListIssueProjectItemsAsync(GitHubProjectRef p, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubProjectIssueItemInfo>>.Success([]));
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

    private sealed class StubGraphQlClient : IGitHubGraphQlClient
    {
        public Task<Result<FlowOS.Tools.GitHub.GraphQL.GraphQlResponse>> QueryAsync(string operationName, string query, object? variables, CancellationToken c)
            => Task.FromResult(Result<FlowOS.Tools.GitHub.GraphQL.GraphQlResponse>.Failure("stub"));
        public Task<Result<FlowOS.Tools.GitHub.GraphQL.GraphQlResponse>> MutateAsync(string operationName, string mutation, object? variables, CancellationToken c)
            => Task.FromResult(Result<FlowOS.Tools.GitHub.GraphQL.GraphQlResponse>.Failure("stub"));
    }

    private sealed class StubLabelService : IGitHubLabelService
    {
        public Task<Result<IReadOnlyList<GitHubLabelInfo>>> ListLabelsAsync(GitHubRepositoryRef r, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubLabelInfo>>.Success([]));
        public Task<Result> EnsureLabelsExistAsync(GitHubRepositoryRef r, IEnumerable<GitHubLabelInfo> labels, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result> ApplyLabelsAsync(GitHubRepositoryRef r, GitHubNodeId id, IEnumerable<string> names, CancellationToken c)
            => Task.FromResult(Result.Success());
        public Task<Result<IReadOnlyList<GitHubLabelInfo>>> DetectUnknownLabelsAsync(GitHubRepositoryRef r, IEnumerable<string> names, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubLabelInfo>>.Success([]));
    }

    private sealed class StubMilestoneService : IGitHubMilestoneService
    {
        public Task<Result<IReadOnlyList<GitHubMilestoneInfo>>> ListMilestonesAsync(GitHubRepositoryRef r, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubMilestoneInfo>>.Success([]));
        public Task<Result<GitHubMilestoneInfo>> ResolveMilestoneAsync(GitHubRepositoryRef r, string t, CancellationToken c)
            => Task.FromResult(Result<GitHubMilestoneInfo>.Failure("not found"));
        public Task<FlowOSProcessResult> ValidateMilestoneAsync(string? title)
            => Task.FromResult(FlowOSProcessResult.Success());
        public Task<Result> AssignMilestoneAsync(GitHubNodeId id, string title, CancellationToken c)
            => Task.FromResult(Result.Success());
    }
}
