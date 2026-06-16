using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Services;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class SyncIssueOperationTests
{
    private static readonly GitHubRepositoryRef Repo = new("org", "repo");

    private static GitHubIssueDetails MakeIssue(
        int number,
        string title,
        string body,
        string[] labelNames,
        string? milestone = null,
        GitHubProjectItemInfo? projectItem = null,
        string state = "open")
    {
        var labels = labelNames.Select(n => new GitHubLabelInfo(n, n, "000000", null)).ToArray();
        var milestoneInfo = milestone is not null ? new GitHubMilestoneInfo(milestone, null, "open", null) : null;
        var projectItems = projectItem is not null
            ? (IReadOnlyList<GitHubProjectItemInfo>)[projectItem]
            : [];
        return new GitHubIssueDetails(
            number, new GitHubNodeId($"ID_{number}"), title, body, state,
            labels, milestoneInfo, [], Repo,
            DateTimeOffset.MinValue, DateTimeOffset.MinValue, null, projectItems);
    }

    private static GitHubProjectItemInfo EmptyProjectItem(string itemId = "ITEM_1", string projectTitle = "FlowOS Roadmap")
        => new(itemId, projectTitle, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    private sealed class StubIssueService(GitHubIssueDetails issue) : IGitHubIssueService
    {
        public List<string> AddedLabels { get; } = [];
        public List<string> RemovedLabels { get; } = [];
        public string? PostedComment { get; private set; }

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<GitHubIssueDetails>.Success(issue));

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

        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef r, int n, string body, CancellationToken c)
        {
            PostedComment = body;
            return Task.FromResult(Result<long>.Success(1L));
        }

        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef r, string t, string b, IEnumerable<string>? l, string? m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId id, string b, bool dry, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> SetMilestoneAsync(GitHubNodeId id, GitHubRepositoryRef r, string m, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef r, string l, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef r, long id, string b, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef r, int n, string m, CancellationToken c)
            => Task.FromResult(Result<long?>.Success((long?)null));

        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef r, int n, CancellationToken c)
            => Task.FromResult(Result<IReadOnlyList<GitHubIssueComment>>.Success(Array.Empty<GitHubIssueComment>()));

        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken c) => throw new NotSupportedException();
    }

    private sealed class StubProjectService(bool addFails = false) : IGitHubProjectService
    {
        public List<(string ItemId, string FieldName, string Value)> SetCalls { get; } = [];
        public List<(string ProjectTitle, string IssueNodeId)> AddCalls { get; } = [];
        public List<GitHubNodeId> AddNodeIds { get; } = [];

        public Task<Result> SetProjectFieldValueAsync(string itemId, string fieldName, string value, CancellationToken c)
        {
            SetCalls.Add((itemId, fieldName, value));
            return Task.FromResult(Result.Success());
        }

        public Task<Result<string>> AddItemToProjectAsync(GitHubProjectRef p, GitHubNodeId id, CancellationToken c)
        {
            if (addFails)
                return Task.FromResult(Result<string>.Failure("Could not resolve to an Organization with the login of 'DMykhalchenko'."));
            AddCalls.Add((p.Title, id.Value));
            AddNodeIds.Add(p.NodeId ?? new GitHubNodeId(string.Empty));
            return Task.FromResult(Result<string>.Success("ITEM_NEW"));
        }

        public Task<Result<GitHubProjectRef>> ResolveProjectAsync(string o, string t, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectFieldDefinition>>> ListProjectFieldsAsync(GitHubProjectRef p, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectIssueItemInfo>>> ListIssueProjectItemsAsync(GitHubProjectRef p, CancellationToken c) => throw new NotSupportedException();
        public Task<Result> ValidateProjectAssignmentAsync(GitHubRepositoryRef r, int n, string t, CancellationToken c) => throw new NotSupportedException();
        public Task<Result<bool>> CheckProjectWriteCapabilityAsync(GitHubProjectRef p, CancellationToken c) => throw new NotSupportedException();
    }

    private static SyncIssueOperation CreateSut(StubIssueService issueService, StubProjectService projectService)
        => new(issueService, new GitHubProcessGuardService(), projectService);

    [Fact]
    public async Task SyncsOwnerRoleAndTeam_WhenDomainLabelPresent()
    {
        var projectItem = EmptyProjectItem();
        var issue = MakeIssue(1, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1", "domain:booking"],
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 1, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Owner Role" && c.Value == "Domain Engineer");
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Team" && c.Value == "Product");
    }

    [Fact]
    public async Task SyncsRisk_WhenPriorityLabelPresent()
    {
        var projectItem = EmptyProjectItem();
        var issue = MakeIssue(2, "[Feature] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nInvariants Covered: N/A\nEvents Affected: None",
            ["type:feature", "priority:P0", "domain:booking"],
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 2, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Risk" && c.Value == "High");
    }

    [Fact]
    public async Task SkipsFieldSync_WhenFieldAlreadyPopulated()
    {
        var projectItem = new GitHubProjectItemInfo("ITEM_1", "FlowOS Roadmap",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Owner Role"] = "Architect",
            });
        var issue = MakeIssue(3, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1", "domain:booking"],
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        await sut.ExecuteAsync(new SyncIssueCommand(Repo, 3, "FlowOS Roadmap"), CancellationToken.None);

        Assert.DoesNotContain(stubProject.SetCalls, c => c.FieldName == "Owner Role");
    }

    [Fact]
    public async Task DoesNotAddNeedsInfoLabel_WhenSkipNeedsInfoAddIsTrue()
    {
        var issue = MakeIssue(4, "[Task] Missing fields",
            "No required fields here.",
            ["type:task", "priority:P1"]);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 4, "FlowOS Roadmap", SkipNeedsInfoAdd: true),
            CancellationToken.None);

        Assert.DoesNotContain("status:needs-info", stubIssue.AddedLabels);
    }

    [Fact]
    public async Task AddsNeedsInfoLabel_WhenViolationsExistAndSkipNeedsInfoAddIsFalse()
    {
        var issue = MakeIssue(5, "[Task] Missing fields",
            "No required fields here.",
            ["type:task", "priority:P1"]);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 5, "FlowOS Roadmap", SkipNeedsInfoAdd: false),
            CancellationToken.None);

        Assert.Contains("status:needs-info", stubIssue.AddedLabels);
    }

    [Fact]
    public async Task SyncsTargetMilestone_WhenMilestoneSetAndFieldEmpty()
    {
        var projectItem = EmptyProjectItem();
        var issue = MakeIssue(7, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1"],
            milestone: "M0 - Foundation",
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 7, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Target Milestone" && c.Value == "M0 - Foundation");
    }

    [Fact]
    public async Task SyncsTraceIds_WhenPresentInBodyAndFieldEmpty()
    {
        var projectItem = EmptyProjectItem();
        var issue = MakeIssue(8, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-SYNC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P2"],
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 8, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Trace IDs" && c.Value == "TRC-SYNC-001");
    }

    [Fact]
    public async Task AutoOnboards_IssueToProject_WhenNotAssigned()
    {
        var issue = MakeIssue(9, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1"]);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 9, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(stubProject.AddCalls);
        Assert.Equal("FlowOS Roadmap", stubProject.AddCalls[0].ProjectTitle);
    }

    [Fact]
    public async Task SyncsFieldsOnNewlyOnboardedItem_WhenIssueNotPreviouslyInProject()
    {
        var issue = MakeIssue(10, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1", "domain:platform"]);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 10, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Priority" && c.Value == "P1");
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Domain" && c.Value == "Platform");
    }

    [Fact]
    public async Task SetsProjectStatusToBacklog_WhenOpenIssueStatusIsEmpty()
    {
        var projectItem = EmptyProjectItem();
        var issue = MakeIssue(15, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1"],
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 15, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Status" && c.Value == "Backlog");
    }

    [Fact]
    public async Task RestoresProjectStatusFromLifecycleLabel_WhenStatusIsEmpty()
    {
        var projectItem = EmptyProjectItem();
        var issue = MakeIssue(17, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1", "status:in-progress"],
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 17, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Status" && c.Value == "In Progress");
    }

    [Fact]
    public async Task SkipsProjectStatusSync_WhenStatusAlreadyPopulated()
    {
        var projectItem = new GitHubProjectItemInfo("ITEM_1", "FlowOS Roadmap",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Status"] = "Ready",
            });
        var issue = MakeIssue(16, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1"],
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        await sut.ExecuteAsync(new SyncIssueCommand(Repo, 16, "FlowOS Roadmap"), CancellationToken.None);

        Assert.DoesNotContain(stubProject.SetCalls, c => c.FieldName == "Status");
    }

    [Fact]
    public async Task RemovesNeedsInfoLabel_WhenNoViolationsRegardlessOfSkipFlag()
    {
        var issue = MakeIssue(6, "[Task] Complete",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1", "status:needs-info"]);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 6, "FlowOS Roadmap", SkipNeedsInfoAdd: true),
            CancellationToken.None);

        Assert.Contains("status:needs-info", stubIssue.RemovedLabels);
    }

    [Fact]
    public async Task OnboardUsesProjectNodeId_WhenProvidedInCommand()
    {
        var issue = MakeIssue(11, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1"]);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 11, "FlowOS Roadmap", ProjectNodeId: "PVT_testNodeId"),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(stubProject.AddCalls);
        Assert.Equal("PVT_testNodeId", stubProject.AddNodeIds[0].Value);
    }

    [Fact]
    public async Task OverwritesTargetMilestone_WhenMilestoneChanged()
    {
        var projectItem = new GitHubProjectItemInfo("ITEM_1", "FlowOS Roadmap",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Target Milestone"] = "M1 - Core Operations MVP",
            });
        var issue = MakeIssue(13, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1"],
            milestone: "M4 - SaaS Hardening",
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 13, "FlowOS Roadmap"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(stubProject.SetCalls, c => c.FieldName == "Target Milestone" && c.Value == "M4 - SaaS Hardening");
    }

    [Fact]
    public async Task SkipsTargetMilestone_WhenAlreadyCorrect()
    {
        var projectItem = new GitHubProjectItemInfo("ITEM_1", "FlowOS Roadmap",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Target Milestone"] = "M4 - SaaS Hardening",
            });
        var issue = MakeIssue(14, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1"],
            milestone: "M4 - SaaS Hardening",
            projectItem: projectItem);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService();
        var sut = CreateSut(stubIssue, stubProject);

        await sut.ExecuteAsync(new SyncIssueCommand(Repo, 14, "FlowOS Roadmap"), CancellationToken.None);

        Assert.DoesNotContain(stubProject.SetCalls, c => c.FieldName == "Target Milestone");
    }

    [Fact]
    public async Task SkipsFieldSync_WhenAddToProjectFails()
    {
        var issue = MakeIssue(12, "[Task] Something",
            "Parent relation: #1\nTrace IDs: TRC-001\nCommand/Query Scope: DoX",
            ["type:task", "priority:P1"]);

        var stubIssue = new StubIssueService(issue);
        var stubProject = new StubProjectService(addFails: true);
        var sut = CreateSut(stubIssue, stubProject);

        var result = await sut.ExecuteAsync(
            new SyncIssueCommand(Repo, 12, "FlowOS Roadmap"),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(stubProject.SetCalls);
        Assert.Contains(result.Value!.Pipeline.ManualOnly, f => f.Code == "OnboardToProjectFailed");
    }
}
