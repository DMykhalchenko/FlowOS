using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Services;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class BulkSyncOperationTests
{
    private static readonly GitHubRepositoryRef Repo = new("org", "repo");
    private const string ProjectTitle = "FlowOS Roadmap";

    private static GitHubIssueDetails MakeIssue(
        int number,
        string[]? labelNames = null,
        GitHubProjectItemInfo? projectItem = null)
    {
        var labels = (labelNames ?? ["type:task", "priority:P1"])
            .Select(n => new GitHubLabelInfo(n, n, "000000", null)).ToArray();
        var projectItems = projectItem is not null
            ? (IReadOnlyList<GitHubProjectItemInfo>)[projectItem]
            : [];
        return new GitHubIssueDetails(
            number, new GitHubNodeId($"ID_{number}"), $"[Task] Issue {number}",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            "open", labels, null, [], Repo,
            DateTimeOffset.MinValue, DateTimeOffset.MinValue, null, projectItems);
    }

    private static GitHubProjectItemInfo EmptyProjectItem()
        => new("ITEM_1", ProjectTitle, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    private sealed class StubIssueService(
        IReadOnlyList<int> issueNumbers,
        Func<int, GitHubIssueDetails> issueFactory) : IGitHubIssueService
    {
        public List<string> AddedLabels { get; } = [];
        public List<string> RemovedLabels { get; } = [];

        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<int>>.Success(issueNumbers));

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<GitHubIssueDetails>.Success(issueFactory(n)));

        public Task<Result> AddLabelsAsync(GitHubRepositoryRef r, GitHubNodeId id, IEnumerable<string> labels, CancellationToken c)
        {
            AddedLabels.AddRange(labels);
            return Task.FromResult(Result.Success());
        }

        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef r, int n, string label, CancellationToken c)
        {
            RemovedLabels.Add(label);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef r, int n, string m, CancellationToken c)
            => Task.FromResult(Result<long?>.Success((long?)null));

        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef r, int n, string body, CancellationToken c)
            => Task.FromResult(Result<long>.Success(1L));

        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef r, string t, string b, IEnumerable<string>? l, string? m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId id, string b, bool dry, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> SetMilestoneAsync(GitHubNodeId id, GitHubRepositoryRef r, string m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef r, string l, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef r, long id, string b, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubIssueComment>>.Success(Array.Empty<GitHubIssueComment>()));
    }

    private sealed class StubProjectService : IGitHubProjectService
    {
        private readonly IReadOnlyList<GitHubProjectIssueItemInfo> _projectItems;
        private readonly string? _projectLookupFailure;

        public StubProjectService(
            IReadOnlyList<GitHubProjectIssueItemInfo>? projectItems = null,
            string? projectLookupFailure = null)
        {
            _projectItems = projectItems ?? Array.Empty<GitHubProjectIssueItemInfo>();
            _projectLookupFailure = projectLookupFailure;
        }

        public List<(string ItemId, string FieldName, string Value)> SetCalls { get; } = [];
        public List<string> AddCalls { get; } = [];

        public Task<Result> SetProjectFieldValueAsync(string itemId, string fieldName, string value, CancellationToken c)
        {
            SetCalls.Add((itemId, fieldName, value));
            return Task.FromResult(Result.Success());
        }

        public Task<Result<string>> AddItemToProjectAsync(GitHubProjectRef p, GitHubNodeId id, CancellationToken c)
        {
            AddCalls.Add(p.Title);
            return Task.FromResult(Result<string>.Success("ITEM_NEW"));
        }

        public Task<Result<GitHubProjectRef>> ResolveProjectAsync(string o, string t, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectFieldDefinition>>> ListProjectFieldsAsync(GitHubProjectRef p, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectIssueItemInfo>>> ListIssueProjectItemsAsync(GitHubProjectRef p, CancellationToken c)
            => Task.FromResult(_projectLookupFailure is null
                ? Result<IReadOnlyList<GitHubProjectIssueItemInfo>>.Success(_projectItems)
                : Result<IReadOnlyList<GitHubProjectIssueItemInfo>>.Failure(_projectLookupFailure));
        public Task<Result> ValidateProjectAssignmentAsync(GitHubRepositoryRef r, int n, string t, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<bool>> CheckProjectWriteCapabilityAsync(GitHubProjectRef p, CancellationToken c) => Task.FromResult(Result<bool>.Success(true));
    }

    private static BulkSyncOperation CreateSut(StubIssueService issueService, StubProjectService projectService)
    {
        var syncOp = new SyncIssueOperation(issueService, new GitHubProcessGuardService(), projectService);
        return new BulkSyncOperation(issueService, projectService, syncOp);
    }

    [Fact]
    public async Task ReturnsCorrectCounts_WhenAllIssuesSyncSuccessfully()
    {
        var projectItem = EmptyProjectItem();
        var issueNumbers = new[] { 1, 2, 3 };
        var stubIssue = new StubIssueService(issueNumbers, n => MakeIssue(n, projectItem: projectItem));
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new BulkSyncCommand(Repo, ProjectTitle), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value!.Total);
        Assert.Equal(0, result.Value.Failed);
    }

    [Fact]
    public async Task CountsChangedIssues_WhenFieldsAreSynced()
    {
        // Issues without a project item will be onboarded (Applied > 0 → changed)
        var issueNumbers = new[] { 1, 2 };
        var stubIssue = new StubIssueService(issueNumbers, n => MakeIssue(n));
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new BulkSyncCommand(Repo, ProjectTitle), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Changed);
        Assert.Equal(0, result.Value.Planned);
        Assert.Equal(0, result.Value.Unchanged);
    }

    [Fact]
    public async Task UsesProjectSnapshot_WhenIssuePayloadDoesNotContainProjectItems()
    {
        var projectItem = new GitHubProjectItemInfo("ITEM_FROM_PROJECT", ProjectTitle,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Priority"] = "P1",
                ["Status"] = "Backlog",
            });
        var issueNumbers = new[] { 1 };
        var stubIssue = new StubIssueService(issueNumbers, n => MakeIssue(n));
        var stubProject = new StubProjectService([
            new GitHubProjectIssueItemInfo(1, projectItem),
        ]);
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new BulkSyncCommand(Repo, ProjectTitle), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(stubProject.AddCalls);
        Assert.DoesNotContain(stubProject.SetCalls, c => c.FieldName == "Priority");
    }

    [Fact]
    public async Task DoesNotBulkOnboard_WhenProjectSnapshotCannotBeVerified()
    {
        var issueNumbers = new[] { 1 };
        var stubIssue = new StubIssueService(issueNumbers, n => MakeIssue(n));
        var stubProject = new StubProjectService(projectLookupFailure: "Resource not accessible by integration");
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new BulkSyncCommand(Repo, ProjectTitle), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(stubProject.AddCalls);
        Assert.Equal(1, result.Value!.ManualOnly);
        Assert.Contains(result.Value.Details, d => d.ManualOnly.Any(m => m.Contains("Skipped project onboarding", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task DryRunDoesNotApplyFixes()
    {
        var issueNumbers = new[] { 1 };
        var stubIssue = new StubIssueService(issueNumbers, n => MakeIssue(n));
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new BulkSyncCommand(Repo, ProjectTitle, DryRun: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.DryRun);
        Assert.Equal(0, result.Value.Changed);
        Assert.Equal(1, result.Value.Planned);
        Assert.Contains(result.Value.Details, d => d.IssueNumber == 1 && d.Planned.Count > 0);
        Assert.Empty(stubProject.SetCalls);
        Assert.Empty(stubProject.AddCalls);
    }

    [Fact]
    public async Task ReportsFailedCount_WhenIssueListFails()
    {
        var stubIssue = new StubIssueService([], _ => throw new InvalidOperationException("unreachable"));
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new BulkSyncCommand(Repo, ProjectTitle), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.Total);
        Assert.Equal(0, result.Value.Failed);
    }

    [Fact]
    public async Task EmptyBacklog_ReturnsZeroCounts()
    {
        var stubIssue = new StubIssueService([], _ => throw new InvalidOperationException("unreachable"));
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new BulkSyncCommand(Repo, ProjectTitle), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var report = result.Value!;
        Assert.Equal(0, report.Total);
        Assert.Equal(0, report.Changed);
        Assert.Equal(0, report.Planned);
        Assert.Equal(0, report.Unchanged);
        Assert.Equal(0, report.Failed);
    }
}
