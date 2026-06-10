using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Tests.Fakes;

internal sealed class FakeRestClient : IGitHubRestClient
{
    private readonly Dictionary<string, GitHubNodeId> _issueNodeIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _issueBodies = new(StringComparer.OrdinalIgnoreCase);
    public List<(GitHubRepositoryRef Repository, int IssueNumber, string Body)> UpdatedBodies { get; } = new();
    public List<(GitHubRepositoryRef Repository, GitHubLabelInfo Label)> EnsuredLabels { get; } = new();

    public void SetupIssueNodeId(GitHubRepositoryRef repository, int issueNumber, string nodeId)
        => _issueNodeIds[$"{repository.FullName}#{issueNumber}"] = new GitHubNodeId(nodeId);

    public void SetupIssueBody(GitHubRepositoryRef repository, int issueNumber, string body)
        => _issueBodies[$"{repository.FullName}#{issueNumber}"] = body;

    public Task<Result<GitHubNodeId>> ResolveIssueNodeIdAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
    {
        var key = $"{repository.FullName}#{issueNumber}";
        return _issueNodeIds.TryGetValue(key, out var nodeId)
            ? Task.FromResult(Result<GitHubNodeId>.Success(nodeId))
            : Task.FromResult(Result<GitHubNodeId>.Failure($"Issue node ID not found for {key}."));
    }

    public Task<Result<string>> ReadIssueBodyAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
    {
        var key = $"{repository.FullName}#{issueNumber}";
        return _issueBodies.TryGetValue(key, out var body)
            ? Task.FromResult(Result<string>.Success(body))
            : Task.FromResult(Result<string>.Failure($"Issue body not found for {key}."));
    }

    public Task<Result> UpdateIssueBodyAsync(GitHubRepositoryRef repository, int issueNumber, string body, bool dryRun, CancellationToken cancellationToken)
    {
        if (!dryRun) UpdatedBodies.Add((repository, issueNumber, body));
        return Task.FromResult(Result.Success());
    }

    public Task<Result<GitHubLabelInfo>> EnsureLabelMetadataAsync(GitHubRepositoryRef repository, GitHubLabelInfo label, CancellationToken cancellationToken)
    {
        EnsuredLabels.Add((repository, label));
        return Task.FromResult(Result<GitHubLabelInfo>.Success(label));
    }

    public Task<Result<bool>> CheckRepositoryReadAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
        => Task.FromResult(Result<bool>.Success(true));

    public Task<Result<IReadOnlyList<GitHubRestMilestoneInfo>>> ListMilestonesRestAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
        => Task.FromResult(Result<IReadOnlyList<GitHubRestMilestoneInfo>>.Success(Array.Empty<GitHubRestMilestoneInfo>()));

    public Task<Result<GitHubRestMilestoneInfo>> CreateMilestoneAsync(GitHubRepositoryRef repository, string title, string? description, string? dueOn, CancellationToken cancellationToken)
        => Task.FromResult(Result<GitHubRestMilestoneInfo>.Success(new GitHubRestMilestoneInfo(1, title, description, "open", null)));

    public Task<Result<GitHubRestMilestoneInfo>> UpdateMilestoneAsync(GitHubRepositoryRef repository, int milestoneNumber, string? description, string? dueOn, string? state, CancellationToken cancellationToken)
        => Task.FromResult(Result<GitHubRestMilestoneInfo>.Success(new GitHubRestMilestoneInfo(milestoneNumber, string.Empty, description, state ?? "open", null)));

    private readonly Dictionary<string, List<GitHubIssueDetails>> _issuesByLabel = new(StringComparer.OrdinalIgnoreCase);
    public List<(GitHubRepositoryRef Repository, int IssueNumber, string LabelName)> RemovedLabels { get; } = new();

    public void SetupIssuesByLabel(string label, IEnumerable<GitHubIssueDetails> issues)
        => _issuesByLabel[label] = issues.ToList();

    public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repository, string label, CancellationToken cancellationToken)
        => Task.FromResult(Result<IReadOnlyList<GitHubIssueDetails>>.Success(
            _issuesByLabel.TryGetValue(label, out var list) ? (IReadOnlyList<GitHubIssueDetails>)list : Array.Empty<GitHubIssueDetails>()));

    public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repository, int issueNumber, string labelName, CancellationToken cancellationToken)
    {
        RemovedLabels.Add((repository, issueNumber, labelName));
        return Task.FromResult(Result.Success());
    }

    public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef repository, int issueNumber, string body, CancellationToken cancellationToken)
        => Task.FromResult(Result<long>.Success(1L));

    public Task<Result> UpdateCommentAsync(GitHubRepositoryRef repository, long commentId, string body, CancellationToken cancellationToken)
        => Task.FromResult(Result.Success());

    public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef repository, int issueNumber, string marker, CancellationToken cancellationToken)
        => Task.FromResult(Result<long?>.Success(null));

    public Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef repository, string title, string head, string @base, string body, CancellationToken cancellationToken)
        => Task.FromResult(Result<(int, string)>.Success((1, "https://github.com/test/pr/1")));

    public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
        => Task.FromResult(Result<IReadOnlyList<GitHubIssueComment>>.Success(Array.Empty<GitHubIssueComment>()));

    private IReadOnlyList<IssueLifecycleInfo> _issuesUpdatedSince = [];
    private IReadOnlyList<(int Number, DateTimeOffset MergedAt)> _mergedPrsSince = [];
    private IReadOnlyList<OpenPullRequestInfo> _openPrs = [];

    public void SetupIssuesUpdatedSince(IReadOnlyList<IssueLifecycleInfo> issues)
        => _issuesUpdatedSince = issues;

    public void SetupMergedPrsSince(IReadOnlyList<(int Number, DateTimeOffset MergedAt)> prs)
        => _mergedPrsSince = prs;

    public void SetupOpenPrs(IReadOnlyList<OpenPullRequestInfo> prs)
        => _openPrs = prs;

    public Task<Result<IReadOnlyList<OpenPullRequestInfo>>> ListOpenPullRequestsAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
        => Task.FromResult(Result<IReadOnlyList<OpenPullRequestInfo>>.Success(_openPrs));

    public Task<Result<IReadOnlyList<IssueLifecycleInfo>>> ListIssueLifecycleSinceAsync(GitHubRepositoryRef repository, DateTimeOffset since, CancellationToken cancellationToken)
        => Task.FromResult(Result<IReadOnlyList<IssueLifecycleInfo>>.Success(_issuesUpdatedSince));

    public Task<Result<IReadOnlyList<(int Number, DateTimeOffset MergedAt)>>> ListMergedPullRequestsSinceAsync(GitHubRepositoryRef repository, DateTimeOffset since, CancellationToken cancellationToken)
        => Task.FromResult(Result<IReadOnlyList<(int, DateTimeOffset)>>.Success(_mergedPrsSince));

    public Task<Result<IReadOnlyList<MergedBranchInfo>>> ListMergedBranchesAsync(GitHubRepositoryRef repository, int? olderThanDays, CancellationToken cancellationToken)
        => Task.FromResult(Result<IReadOnlyList<MergedBranchInfo>>.Success(Array.Empty<MergedBranchInfo>()));

    public Task<Result> DeleteBranchAsync(GitHubRepositoryRef repository, string branchName, CancellationToken cancellationToken)
        => Task.FromResult(Result.Success());

    public Task<Result<string>> GetPullRequestHeadShaAsync(GitHubRepositoryRef repository, int prNumber, CancellationToken cancellationToken)
        => Task.FromResult(Result<string>.Success(string.Empty));

    public Task<Result> PostCommitStatusAsync(GitHubRepositoryRef repository, string sha, string state, string context, string? description, CancellationToken cancellationToken)
        => Task.FromResult(Result.Success());
}
