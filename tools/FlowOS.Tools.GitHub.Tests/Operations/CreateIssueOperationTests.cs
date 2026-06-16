using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class CreateIssueOperationTests
{
    private static readonly GitHubRepositoryRef Repository = new("DMykhalchenko", "FlowOS");
    private static readonly string[] ValidLabels = { "type:chore", "priority:P2", "domain:documentation" };

    [Fact]
    public async Task ExecuteAsync_CreatesIssue_WhenValidAndConfirmed()
    {
        var service = new RecordingIssueService(createdNumber: 101);
        var operation = new CreateIssueOperation(service);

        var result = await operation.ExecuteAsync(
            new CreateIssueCommand(Repository, "A title", "Body", ValidLabels, "M5 - Practitioner Platform", Confirm: true),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(101, result.Value!.IssueNumber);
        Assert.Equal("https://github.com/DMykhalchenko/FlowOS/issues/101", result.Value.Url);
        Assert.True(service.CreateCalled);
    }

    [Fact]
    public async Task ExecuteAsync_BlocksCreate_WhenValidationFails()
    {
        var service = new RecordingIssueService(createdNumber: 1);
        var operation = new CreateIssueOperation(service);

        var result = await operation.ExecuteAsync(
            new CreateIssueCommand(Repository, "A title", "Body", new[] { "type:chore", "priority:P2" }, "M5", Confirm: true),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(service.CreateCalled);
        Assert.Contains(result.Errors, e => e.Contains("domain:", System.StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExecuteAsync_RefusesWithoutConfirm_EvenWhenValid()
    {
        var service = new RecordingIssueService(createdNumber: 1);
        var operation = new CreateIssueOperation(service);

        var result = await operation.ExecuteAsync(
            new CreateIssueCommand(Repository, "A title", "Body", ValidLabels, "M5", Confirm: false),
            CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(service.CreateCalled);
        Assert.Contains(result.Errors, e => e.Contains("--confirm", System.StringComparison.Ordinal));
    }

    private sealed class RecordingIssueService : IGitHubIssueService
    {
        private readonly int _createdNumber;

        public RecordingIssueService(int createdNumber) => _createdNumber = createdNumber;

        public bool CreateCalled { get; private set; }

        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef repository, string title, string body, IEnumerable<string>? labels, string? milestoneTitle, CancellationToken cancellationToken)
        {
            CreateCalled = true;
            var issue = new GitHubIssueDetails(
                _createdNumber,
                new GitHubNodeId($"issue-{_createdNumber}"),
                title,
                body,
                "OPEN",
                Array.Empty<GitHubLabelInfo>(),
                Milestone: null,
                Array.Empty<string>(),
                repository,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch,
                Author: null,
                Array.Empty<GitHubProjectItemInfo>());
            return Task.FromResult(Result<GitHubIssueDetails>.Success(issue));
        }

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId issueId, string body, bool dryRun, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> AddLabelsAsync(GitHubRepositoryRef repository, GitHubNodeId issueId, IEnumerable<string> labelNames, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> SetMilestoneAsync(GitHubNodeId issueId, GitHubRepositoryRef repository, string milestoneTitle, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repository, string label, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef repository, string[]? states, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repository, int issueNumber, string labelName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef repository, int issueNumber, string body, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef repository, long commentId, string body, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef repository, int issueNumber, string marker, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
