using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Milestone;
using FlowOS.Tools.GitHub.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Milestone;

public sealed class MilestoneNormalizeOperationTests
{
    private static FlowOSMilestoneDefinition Def(string title, string description = "A description", string? dueDate = null)
        => new() { Title = title, Description = description, DueDate = dueDate };

    private static GitHubRestMilestoneInfo Gh(int number, string title, string? description = null, string state = "open", DateTimeOffset? dueOn = null)
        => new(number, title, description, state, dueOn);

    [Fact]
    public void ClassifyActions_MissingFullyDefinedMilestone_IsSafeToApply()
    {
        var configured = new[] { Def("M0 - Foundation", "The foundation milestone.") };
        var github = Array.Empty<GitHubRestMilestoneInfo>();

        var actions = MilestoneNormalizeOperation.ClassifyActions(configured, github);

        var action = Assert.Single(actions);
        Assert.Equal("M0 - Foundation", action.Title);
        Assert.Equal(MilestoneNormalizationClassification.SafeToApply, action.Classification);
        Assert.Equal(MilestoneNormalizationActionType.Missing, action.ActionType);
    }

    [Fact]
    public void ClassifyActions_MissingMilestoneWithoutDescription_IsRequiresConfirmation()
    {
        var configured = new[] { new FlowOSMilestoneDefinition { Title = "M1 - MVP", Description = string.Empty } };
        var github = Array.Empty<GitHubRestMilestoneInfo>();

        var actions = MilestoneNormalizeOperation.ClassifyActions(configured, github);

        var action = Assert.Single(actions);
        Assert.Equal(MilestoneNormalizationClassification.RequiresConfirmation, action.Classification);
    }

    [Fact]
    public void ClassifyActions_AmbiguousPartialTitleMatch_IsManualOnly()
    {
        var configured = new[] { Def("M0 - Foundation & Pre-MVP Setup", "The foundation milestone.") };
        var github = new[] { Gh(1, "M0 - Foundation") };

        var actions = MilestoneNormalizeOperation.ClassifyActions(configured, github);

        var action = actions.First(a => a.Title == "M0 - Foundation & Pre-MVP Setup");
        Assert.Equal(MilestoneNormalizationClassification.ManualOnly, action.Classification);
        Assert.Equal(MilestoneNormalizationActionType.Ambiguous, action.ActionType);
    }

    [Fact]
    public void ClassifyActions_ExactMatchNoMismatch_ProducesNoAction()
    {
        var configured = new[] { Def("M0 - Foundation", "The foundation milestone.") };
        var github = new[] { Gh(1, "M0 - Foundation", "The foundation milestone.") };

        var actions = MilestoneNormalizeOperation.ClassifyActions(configured, github);

        Assert.Empty(actions.Where(a => a.Title == "M0 - Foundation" && a.Classification != MilestoneNormalizationClassification.Info));
    }

    [Fact]
    public void ClassifyActions_DescriptionMismatch_IsRequiresConfirmation()
    {
        var configured = new[] { Def("M0 - Foundation", "Updated description.") };
        var github = new[] { Gh(1, "M0 - Foundation", "Old description.") };

        var actions = MilestoneNormalizeOperation.ClassifyActions(configured, github);

        var action = Assert.Single(actions);
        Assert.Equal(MilestoneNormalizationClassification.RequiresConfirmation, action.Classification);
        Assert.Equal(MilestoneNormalizationActionType.Mismatch, action.ActionType);
    }

    [Fact]
    public void ClassifyActions_UnknownGitHubMilestone_IsInfoOnly()
    {
        var configured = Array.Empty<FlowOSMilestoneDefinition>();
        var github = new[] { Gh(1, "Unrelated Milestone") };

        var actions = MilestoneNormalizeOperation.ClassifyActions(configured, github);

        var action = Assert.Single(actions);
        Assert.Equal(MilestoneNormalizationClassification.Info, action.Classification);
        Assert.Equal(MilestoneNormalizationActionType.UnknownGitHub, action.ActionType);
    }

    [Fact]
    public void ClassifyActions_NoConfiguredMilestones_NoSafeToApplyActions()
    {
        var configured = Array.Empty<FlowOSMilestoneDefinition>();
        var github = new[] { Gh(1, "Milestone A"), Gh(2, "Milestone B") };

        var actions = MilestoneNormalizeOperation.ClassifyActions(configured, github);

        Assert.DoesNotContain(actions, a => a.Classification == MilestoneNormalizationClassification.SafeToApply);
    }

    [Fact]
    public async Task ExecuteAsync_DryRun_NoMutationsCalled()
    {
        var roadmapPath = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(roadmapPath, """
            {
              "milestones": [
                { "title": "M0 - Foundation", "description": "The foundation milestone." }
              ]
            }
            """);

            var fakeRest = new FakeRestClient();
            var reader = new FlowOS.Tools.GitHub.LocalRules.FlowOSMilestoneRoadmapReader();
            var operation = new MilestoneNormalizeOperation(fakeRest, reader);

            var result = await operation.ExecuteAsync(
                new MilestoneNormalizeParams(
                    new GitHubRepositoryRef("owner", "repo"),
                    roadmapPath,
                    Path.GetTempPath(),
                    Apply: false,
                    Confirm: false
                ),
                CancellationToken.None
            );

            Assert.True(result.IsSuccess);
            Assert.True(result.Value!.DryRun);
            Assert.Equal(0, fakeRest.CreateCallCount);
            Assert.Equal(0, fakeRest.UpdateCallCount);
        }
        finally
        {
            File.Delete(roadmapPath);
        }
    }

    [Fact]
    public async Task ExecuteAsync_ApplyRequiresConfirmFlag()
    {
        var fakeRest = new FakeRestClient();
        var reader = new FlowOS.Tools.GitHub.LocalRules.FlowOSMilestoneRoadmapReader();
        var operation = new MilestoneNormalizeOperation(fakeRest, reader);

        var result = await operation.ExecuteAsync(
            new MilestoneNormalizeParams(
                new GitHubRepositoryRef("owner", "repo"),
                "nonexistent.json",
                Path.GetTempPath(),
                Apply: true,
                Confirm: false
            ),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.DryRun);
        Assert.Equal(0, fakeRest.CreateCallCount);
    }

    [Fact]
    public async Task ExecuteAsync_ConfigDefaults_UsedWhenRoadmapMissing()
    {
        var fakeRest = new FakeRestClient();
        var reader = new FlowOS.Tools.GitHub.LocalRules.FlowOSMilestoneRoadmapReader();
        var operation = new MilestoneNormalizeOperation(fakeRest, reader);

        var result = await operation.ExecuteAsync(
            new MilestoneNormalizeParams(
                new GitHubRepositoryRef("owner", "repo"),
                "scripts/github/milestones.flowos.json",
                Path.GetTempPath(),
                Apply: false,
                Confirm: false
            ),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.DryRun);
        var infoActions = result.Value.Actions.Where(a => a.Classification == MilestoneNormalizationClassification.Info).ToList();
        Assert.All(infoActions, a => Assert.Equal(MilestoneNormalizationActionType.UnknownGitHub, a.ActionType));
    }

    private sealed class FakeRestClient : FlowOS.Tools.GitHub.Abstraction.IGitHubRestClient
    {
        public int CreateCallCount { get; private set; }
        public int UpdateCallCount { get; private set; }

        public Task<FlowOS.Tools.GitHub.Common.Result<GitHubNodeId>> ResolveIssueNodeIdAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<GitHubNodeId>.Success(new GitHubNodeId("fake")));

        public Task<FlowOS.Tools.GitHub.Common.Result<string>> ReadIssueBodyAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<string>.Success(string.Empty));

        public Task<FlowOS.Tools.GitHub.Common.Result> UpdateIssueBodyAsync(GitHubRepositoryRef repository, int issueNumber, string body, bool dryRun, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result.Success());

        public Task<FlowOS.Tools.GitHub.Common.Result<GitHubLabelInfo>> EnsureLabelMetadataAsync(GitHubRepositoryRef repository, GitHubLabelInfo label, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<GitHubLabelInfo>.Success(label));

        public Task<FlowOS.Tools.GitHub.Common.Result<bool>> CheckRepositoryReadAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<bool>.Success(true));

        public Task<FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<GitHubRestMilestoneInfo>>> ListMilestonesRestAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<GitHubRestMilestoneInfo>>.Success(Array.Empty<GitHubRestMilestoneInfo>()));

        public Task<FlowOS.Tools.GitHub.Common.Result<GitHubRestMilestoneInfo>> CreateMilestoneAsync(GitHubRepositoryRef repository, string title, string? description, string? dueOn, CancellationToken cancellationToken)
        {
            CreateCallCount++;
            return Task.FromResult(FlowOS.Tools.GitHub.Common.Result<GitHubRestMilestoneInfo>.Success(new GitHubRestMilestoneInfo(1, title, description, "open", null)));
        }

        public Task<FlowOS.Tools.GitHub.Common.Result<GitHubRestMilestoneInfo>> UpdateMilestoneAsync(GitHubRepositoryRef repository, int milestoneNumber, string? description, string? dueOn, string? state, CancellationToken cancellationToken)
        {
            UpdateCallCount++;
            return Task.FromResult(FlowOS.Tools.GitHub.Common.Result<GitHubRestMilestoneInfo>.Success(new GitHubRestMilestoneInfo(milestoneNumber, "title", description, state ?? "open", null)));
        }

        public Task<FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repository, string label, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<GitHubIssueDetails>>.Success(Array.Empty<GitHubIssueDetails>()));

        public Task<FlowOS.Tools.GitHub.Common.Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repository, int issueNumber, string labelName, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result.Success());

        public Task<FlowOS.Tools.GitHub.Common.Result<long>> PostCommentAsync(GitHubRepositoryRef repository, int issueNumber, string body, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<long>.Success(1L));

        public Task<FlowOS.Tools.GitHub.Common.Result> UpdateCommentAsync(GitHubRepositoryRef repository, long commentId, string body, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result.Success());

        public Task<FlowOS.Tools.GitHub.Common.Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef repository, int issueNumber, string marker, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<long?>.Success(null));

        public Task<FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<GitHubIssueComment>>.Success(Array.Empty<GitHubIssueComment>()));

        public Task<FlowOS.Tools.GitHub.Common.Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef repository, string title, string head, string @base, string body, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<(int, string)>.Success((1, "https://github.com/test/pr/1")));

        public Task<FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<FlowOS.Tools.GitHub.Models.IssueLifecycleInfo>>> ListIssueLifecycleSinceAsync(GitHubRepositoryRef repository, DateTimeOffset since, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<FlowOS.Tools.GitHub.Models.IssueLifecycleInfo>>.Success([]));

        public Task<FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<(int Number, DateTimeOffset MergedAt)>>> ListMergedPullRequestsSinceAsync(GitHubRepositoryRef repository, DateTimeOffset since, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<(int, DateTimeOffset)>>.Success([]));

        public Task<FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<FlowOS.Tools.GitHub.Models.OpenPullRequestInfo>>> ListOpenPullRequestsAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<FlowOS.Tools.GitHub.Models.OpenPullRequestInfo>>.Success([]));

        public Task<FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<FlowOS.Tools.GitHub.Models.MergedBranchInfo>>> ListMergedBranchesAsync(GitHubRepositoryRef repository, int? olderThanDays, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<IReadOnlyList<FlowOS.Tools.GitHub.Models.MergedBranchInfo>>.Success([]));

        public Task<FlowOS.Tools.GitHub.Common.Result> DeleteBranchAsync(GitHubRepositoryRef repository, string branchName, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result.Success());
        public Task<FlowOS.Tools.GitHub.Common.Result<string>> GetPullRequestHeadShaAsync(GitHubRepositoryRef repository, int prNumber, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result<string>.Success(string.Empty));
        public Task<FlowOS.Tools.GitHub.Common.Result> PostCommitStatusAsync(GitHubRepositoryRef repository, string sha, string state, string context, string? description, CancellationToken cancellationToken)
            => Task.FromResult(FlowOS.Tools.GitHub.Common.Result.Success());
    }
}
