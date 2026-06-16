using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class CollectIssueWorkContextOperationTests
{
    private static readonly GitHubRepositoryRef Repo = new("org", "repo");

    [Fact]
    public async Task ExecuteAsync_WritesArtifact_WithIssueMetadata()
    {
        var issue = MakeIssue(42, "[Task] Build lifecycle tool",
            body: "Parent relation: #10\nTrace IDs: TRC-X",
            labels: new[] { "type:task", "domain:platform" },
            milestone: "M0 - Foundation");
        var comments = new[]
        {
            new GitHubIssueComment(1, "alice", "Implementation note.", DateTimeOffset.UtcNow),
        };
        var issueService = new StubIssueService(issue, comments);
        var outputPath = Path.Combine(Path.GetTempPath(), $"work-context-{Guid.NewGuid()}.json");

        try
        {
            var operation = new CollectIssueWorkContextOperation(issueService);
            var result = await operation.ExecuteAsync(
                new CollectIssueWorkContextCommand(Repo, 42, outputPath), CancellationToken.None);

            Assert.True(result.IsSuccess);
            var report = result.Value!;
            Assert.Equal(42, report.Context.IssueNumber);
            Assert.Equal("M0 - Foundation", report.Context.Milestone);
            Assert.Equal(new[] { "type:task", "domain:platform" }, report.Context.Labels);
            Assert.Single(report.Context.Comments);
            Assert.Equal("alice", report.Context.Comments[0].Author);
            Assert.True(File.Exists(outputPath));
        }
        finally
        {
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    [Fact]
    public async Task ExecuteAsync_ParsesParentRelation_FromBodyMirror()
    {
        var issue = MakeIssue(50, "[Task] Test",
            body: "Parent relation: #99\nTrace IDs: TRC-Y",
            labels: Array.Empty<string>());
        var issueService = new StubIssueService(issue, Array.Empty<GitHubIssueComment>());
        var outputPath = Path.Combine(Path.GetTempPath(), $"work-context-{Guid.NewGuid()}.json");

        try
        {
            var operation = new CollectIssueWorkContextOperation(issueService);
            var result = await operation.ExecuteAsync(
                new CollectIssueWorkContextCommand(Repo, 50, outputPath), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Single(result.Value!.Context.Relations);
            Assert.Equal(99, result.Value!.Context.Relations[0].ParentIssueNumber);
        }
        finally
        {
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    [Fact]
    public async Task ExecuteAsync_ReportsManualVerification_WhenNoProjectItems()
    {
        var issue = MakeIssue(51, "[Task] No project", body: "Trace IDs: TRC-Z", labels: Array.Empty<string>());
        var issueService = new StubIssueService(issue, Array.Empty<GitHubIssueComment>());
        var outputPath = Path.Combine(Path.GetTempPath(), $"work-context-{Guid.NewGuid()}.json");

        try
        {
            var operation = new CollectIssueWorkContextOperation(issueService);
            var result = await operation.ExecuteAsync(
                new CollectIssueWorkContextCommand(Repo, 51, outputPath), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Contains(result.Value!.Context.ManualVerificationRequired,
                m => m.Contains("Project v2 fields not available"));
        }
        finally
        {
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    [Fact]
    public async Task ExecuteAsync_ReportsManualVerification_WhenCommentsFetchFails()
    {
        var issue = MakeIssue(52, "[Task] Comment fail", body: "Trace IDs: TRC-W", labels: Array.Empty<string>());
        var issueService = new StubIssueService(issue, null); // null means fail
        var outputPath = Path.Combine(Path.GetTempPath(), $"work-context-{Guid.NewGuid()}.json");

        try
        {
            var operation = new CollectIssueWorkContextOperation(issueService);
            var result = await operation.ExecuteAsync(
                new CollectIssueWorkContextCommand(Repo, 52, outputPath), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Contains(result.Value!.Context.ManualVerificationRequired,
                m => m.Contains("comments could not be fetched"));
        }
        finally
        {
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    private static GitHubIssueDetails MakeIssue(int number, string title, string body, string[] labels, string? milestone = null)
        => new(
            number,
            new GitHubNodeId($"issue-{number}"),
            title,
            body,
            "OPEN",
            labels.Select(l => new GitHubLabelInfo(l, l, null)).ToList(),
            milestone is null ? null : new GitHubMilestoneInfo(milestone, null, "open", null),
            Array.Empty<string>(),
            Repo,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            "author",
            Array.Empty<GitHubProjectItemInfo>());

    private sealed class StubIssueService : IGitHubIssueService
    {
        private readonly GitHubIssueDetails _issue;
        private readonly IReadOnlyList<GitHubIssueComment>? _comments;

        public StubIssueService(GitHubIssueDetails issue, IReadOnlyList<GitHubIssueComment>? comments)
        {
            _issue = issue;
            _comments = comments;
        }

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<GitHubIssueDetails>.Success(_issue));

        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => _comments is null
                ? Task.FromResult(Result<IReadOnlyList<GitHubIssueComment>>.Failure("simulated failure"))
                : Task.FromResult(Result<IReadOnlyList<GitHubIssueComment>>.Success(_comments));

        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken c) => throw new NotSupportedException();

        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef r, string t, string b, IEnumerable<string>? l, string? m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId id, string b, bool d, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddLabelsAsync(GitHubRepositoryRef r, GitHubNodeId id, IEnumerable<string> l, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> SetMilestoneAsync(GitHubNodeId id, GitHubRepositoryRef r, string m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef r, string l, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef r, int n, string l, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef r, int n, string b, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef r, long id, string b, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef r, int n, string m, CancellationToken c) => throw new NotSupportedException();
    }
}
