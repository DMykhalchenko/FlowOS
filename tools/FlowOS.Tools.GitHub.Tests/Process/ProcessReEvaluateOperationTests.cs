using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Services;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Process;

public sealed class ProcessReEvaluateOperationTests
{
    private static readonly GitHubRepositoryRef Repo = new("org", "repo");

    private static GitHubIssueDetails MakeIssue(int number, string title, string body, params string[] labelNames)
    {
        var labels = labelNames.Select(n => new GitHubLabelInfo(n, n, "000000", null)).ToArray();
        return new GitHubIssueDetails(number, new GitHubNodeId($"ID_{number}"), title, body, "open",
            labels, null, [], Repo, DateTimeOffset.MinValue, DateTimeOffset.MinValue, null, []);
    }

    private sealed class StubIssueService(IEnumerable<GitHubIssueDetails> issues) : IGitHubIssueService
    {
        private readonly List<(int Number, string Label)> _removed = [];
        public IReadOnlyList<(int Number, string Label)> RemovedLabels => _removed;

        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repo, string label, CancellationToken ct)
            => Task.FromResult(Result<IReadOnlyList<GitHubIssueDetails>>.Success((IReadOnlyList<GitHubIssueDetails>)issues.ToList()));

        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repo, int issueNumber, string labelName, CancellationToken ct)
        {
            _removed.Add((issueNumber, labelName));
            return Task.FromResult(Result.Success());
        }

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef r, int n, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef r, string t, string b, IEnumerable<string>? l, string? m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId id, string body, bool dry, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddLabelsAsync(GitHubRepositoryRef r, GitHubNodeId id, IEnumerable<string> labels, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> SetMilestoneAsync(GitHubNodeId id, GitHubRepositoryRef r, string m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef r, int n, string b, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef r, long id, string b, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef r, int n, string m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef r, int n, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken c) => throw new NotSupportedException();
    }

    private static ProcessReEvaluateOperation CreateSut(StubIssueService issueService)
        => new(issueService, new GitHubProcessGuardService());

    [Fact]
    public async Task Should_IdentifyFalsePositive_When_TaskIssueHasAllBodyFields()
    {
        var stub = new StubIssueService([
            MakeIssue(1, "[Task] Do something",
                "Parent relation: #10\nTrace IDs: TRC-001\nCommand/Query Scope: DoSomething",
                "type:task", "priority:P1", "status:needs-info")
        ]);

        var result = await CreateSut(stub).ExecuteAsync(new ProcessReEvaluateParams(Repo, Apply: false, DryRun: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!.FalsePositives);
        Assert.Empty(result.Value!.GenuineGaps);
    }

    [Fact]
    public async Task Should_IdentifyGenuineGap_When_TaskIssueIsMissingTraceIds()
    {
        var stub = new StubIssueService([
            MakeIssue(2, "[Task] Missing trace",
                "Parent relation: #10\nCommand/Query Scope: DoSomething",
                "type:task", "priority:P1", "status:needs-info")
        ]);

        var result = await CreateSut(stub).ExecuteAsync(new ProcessReEvaluateParams(Repo, Apply: false, DryRun: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.FalsePositives);
        Assert.Single(result.Value!.GenuineGaps);
        Assert.Contains(result.Value!.GenuineGaps[0].Violations, v => v.Code == "MissingTraceIds");
    }

    [Fact]
    public async Task Should_RemoveLabel_When_ApplyConfirmAndFalsePositive()
    {
        var stub = new StubIssueService([
            MakeIssue(3, "[Task] Complete task",
                "Parent relation: #10\nTrace IDs: TRC-001\nCommand/Query Scope: DoSomething",
                "type:task", "priority:P1", "status:needs-info")
        ]);

        await CreateSut(stub).ExecuteAsync(new ProcessReEvaluateParams(Repo, Apply: true, DryRun: false), CancellationToken.None);

        Assert.Single(stub.RemovedLabels);
        Assert.Equal(3, stub.RemovedLabels[0].Number);
        Assert.Equal("status:needs-info", stub.RemovedLabels[0].Label);
    }

    [Fact]
    public async Task Should_NotRemoveLabel_When_DryRun()
    {
        var stub = new StubIssueService([
            MakeIssue(4, "[Task] Complete task",
                "Parent relation: #10\nTrace IDs: TRC-001\nCommand/Query Scope: DoSomething",
                "type:task", "priority:P1", "status:needs-info")
        ]);

        var result = await CreateSut(stub).ExecuteAsync(new ProcessReEvaluateParams(Repo, Apply: true, DryRun: true), CancellationToken.None);

        Assert.Empty(stub.RemovedLabels);
        Assert.Single(result.Value!.FalsePositives);
    }

    [Fact]
    public async Task Should_IdentifyGenuineGap_When_EpicMissingTraceScopeAndCoverageGoal()
    {
        var stub = new StubIssueService([
            MakeIssue(5, "[Epic] Some epic", "Epic content without required fields.",
                "type:epic", "priority:P1", "status:needs-info")
        ]);

        var result = await CreateSut(stub).ExecuteAsync(new ProcessReEvaluateParams(Repo, Apply: false, DryRun: false), CancellationToken.None);

        var violations = result.Value!.GenuineGaps[0].Violations;
        Assert.Contains(violations, v => v.Code == "MissingTraceScope");
        Assert.Contains(violations, v => v.Code == "MissingCoverageGoal");
    }

    [Fact]
    public async Task Should_IdentifyFalsePositive_When_FeatureHasAllBodyFields()
    {
        var stub = new StubIssueService([
            MakeIssue(6, "[Feature] Some feature",
                "Parent relation: #10\nTrace IDs: TRC-001\nInvariants Covered: INV-1\nEvents Affected: None",
                "type:feature", "priority:P1", "status:needs-info")
        ]);

        var result = await CreateSut(stub).ExecuteAsync(new ProcessReEvaluateParams(Repo, Apply: false, DryRun: false), CancellationToken.None);

        Assert.Single(result.Value!.FalsePositives);
        Assert.Empty(result.Value!.GenuineGaps);
    }

    [Fact]
    public async Task Should_IdentifyFalsePositive_When_TaskUsesGitHubFormHeadingFormat()
    {
        // GitHub issue form templates render fields as H3 headings, not inline "Key: value" pairs.
        var body = "## Parent relation\nhttps://github.com/owner/repo/issues/10\n\n## Trace IDs\nTRC-001, TRC-002\n\n## Command/Query Scope\nDoSomething, GetSomething\n";
        var stub = new StubIssueService([
            MakeIssue(7, "[Task] Form-format task", body, "type:task", "priority:P1", "status:needs-info")
        ]);

        var result = await CreateSut(stub).ExecuteAsync(new ProcessReEvaluateParams(Repo, Apply: false, DryRun: false), CancellationToken.None);

        Assert.Single(result.Value!.FalsePositives);
        Assert.Empty(result.Value!.GenuineGaps);
    }
}
