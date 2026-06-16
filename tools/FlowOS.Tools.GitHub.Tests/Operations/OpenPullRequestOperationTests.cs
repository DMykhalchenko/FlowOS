using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Process;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class OpenPullRequestOperationTests
{
    private static readonly GitHubRepositoryRef Repository = new("org", "repo");

    [Fact]
    public async Task ExecuteAsync_GeneratesTaskPrBody_FromIssueMetadata()
    {
        var issue = Issue(
            number: 248,
            title: "[Task] Enforce agent PR creation through issue-aware tooling",
            body: """
Parent relation: #247

Task objective
Implement issue-aware PR creation.

Scope
- Extend FlowOS.Tools.GitHub.

Definition of done for this task
- [ ] PR body follows template.

Trace IDs: TRC-GOV

Command/Query Scope: OpenPullRequestFromIssue
""",
            labels: new[] { "type:task", "domain:platform" },
            projectItems: new[] { ProjectItem("FlowOS Roadmap", new Dictionary<string, string> { ["Status"] = "Ready" }) });
        var issueService = new RecordingIssueService(issue);
        var pullRequests = new RecordingPullRequestService();
        var operation = new OpenPullRequestOperation(issueService, pullRequests, new RecordingProjectService());

        var result = await operation.ExecuteAsync(Command(248), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var body = result.Value!.GeneratedBody;
        Assert.Contains("## Summary", body);
        Assert.Contains("## Related Issues", body);
        Assert.Contains("Closes #248", body);
        Assert.Contains("Related: #247", body);
        Assert.Contains("## Scope / Impact", body);
        Assert.Contains("Milestone: M1 - Core Operations MVP", body);
        Assert.Contains("Labels: type:task, domain:platform", body);
        Assert.Contains("Project context: FlowOS Roadmap (Status=Ready)", body);
        Assert.Contains("## Validation", body);
        Assert.Contains("PR body follows template", body);
        Assert.Contains("Trace IDs: TRC-GOV", body);
        Assert.Contains("Command/Query Scope: OpenPullRequestFromIssue", body);
        Assert.Contains(result.Value.ManualVerificationRequired, item => item.Contains("Project v2 metadata is Manual Verification Required"));
        Assert.Equal(new[] { "type:task", "domain:platform" }, issueService.AppliedLabels);
        Assert.Equal("M1 - Core Operations MVP", issueService.AppliedMilestone);
    }

    [Fact]
    public async Task ExecuteAsync_GeneratesFeaturePrBody_WithInvariantsAndEvents()
    {
        var issue = Issue(
            number: 301,
            title: "[Feature] Scheduling workflow",
            body: """
Parent relation: #300

Feature summary
Deliver scheduling workflow.

Acceptance criteria
- [ ] Schedule can be created.

Tenant and role impact
Studio-owned scheduling data only.

Test plan
Unit and integration tests.

Trace IDs: TRC-SCH

Invariants Covered: INV-SCH-001

Events Affected: ScheduleCreated
""",
            labels: new[] { "type:feature", "domain:scheduling" });
        var operation = new OpenPullRequestOperation(new RecordingIssueService(issue), new RecordingPullRequestService(), new RecordingProjectService());

        var result = await operation.ExecuteAsync(Command(301), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var body = result.Value!.GeneratedBody;
        Assert.Contains("Closes #301", body);
        Assert.Contains("Related: #300", body);
        Assert.Contains("Trace IDs: TRC-SCH", body);
        Assert.Contains("Invariants: INV-SCH-001", body);
        Assert.Contains("Events: ScheduleCreated", body);
        Assert.Contains("Unit and integration tests.", body);
    }

    [Fact]
    public async Task ExecuteAsync_ReportsManualVerification_WhenTraceAndValidationAreMissing()
    {
        var issue = Issue(400, "[Task] Missing metadata", "Task objective\nDo the thing.");
        var operation = new OpenPullRequestOperation(new RecordingIssueService(issue), new RecordingPullRequestService(), new RecordingProjectService());

        var result = await operation.ExecuteAsync(Command(400), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("Trace IDs: TRC-TBD (Manual Verification Required before merge)", result.Value!.GeneratedBody);
        Assert.Contains("Manual Verification Required: linked issue did not include parseable validation expectations.", result.Value.GeneratedBody);
        Assert.Contains(result.Value.ManualVerificationRequired, item => item.Contains("Trace IDs missing"));
        Assert.Contains(result.Value.ManualVerificationRequired, item => item.Contains("Validation expectations missing"));
    }

    [Fact]
    public async Task ExecuteAsync_OnboardsPrToProject_AndSetsInferredFields_WhenProjectTitleProvided()
    {
        var issue = Issue(
            number: 500,
            title: "[Task] Wire project onboarding",
            body: "Parent relation: #499\n\nTask objective\nDo the thing.\n\nDefinition of done for this task\n- [ ] Done.\n\nTrace IDs: TRC-PROJ-001\nCommand/Query Scope: OnboardPr",
            labels: ["type:task", "priority:P1", "domain:platform"]);
        var projectService = new RecordingProjectService();
        var operation = new OpenPullRequestOperation(new RecordingIssueService(issue), new RecordingPullRequestService(), projectService);

        var result = await operation.ExecuteAsync(
            new OpenPullRequestCommand(Repository, "task/wire-500", "main", 500, new FlowOSPullRequestTemplateDefinition(), ProjectTitle: "FlowOS Roadmap"),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(projectService.AddCalls);
        Assert.Equal("FlowOS Roadmap", projectService.AddCalls[0]);
        Assert.Contains(projectService.SetFieldCalls, c => c.FieldName == "Priority" && c.Value == "P1");
        Assert.Contains(projectService.SetFieldCalls, c => c.FieldName == "Status" && c.Value == "In Review");
        Assert.Contains(projectService.SetFieldCalls, c => c.FieldName == "Work Type" && c.Value == "Task");
        Assert.Contains(projectService.SetFieldCalls, c => c.FieldName == "Owner Role" && c.Value == "Platform Engineer");
        Assert.Contains(projectService.SetFieldCalls, c => c.FieldName == "Status" && c.Value == "In Review");
        Assert.Contains(result.Value!.ManualVerificationRequired, item => item.Contains("added to project 'FlowOS Roadmap'"));
    }

    [Fact]
    public async Task ExecuteAsync_ParsesTraceIds_FromMarkdownSectionHeading()
    {
        var issue = Issue(
            number: 610,
            title: "[Feature] Section-form trace ids",
            body: "Feature summary\nDo it.\n\nTest plan\nTests.\n\n## Trace IDs\n\nTRC-SECTION-001\n\n## Notes\nx",
            labels: new[] { "type:feature", "domain:scheduling" });
        var operation = new OpenPullRequestOperation(new RecordingIssueService(issue), new RecordingPullRequestService(), new RecordingProjectService());

        var result = await operation.ExecuteAsync(Command(610), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("Trace IDs: TRC-SECTION-001", result.Value!.GeneratedBody);
        Assert.DoesNotContain(result.Value.ManualVerificationRequired, item => item.Contains("Trace IDs missing"));
    }

    [Fact]
    public async Task ExecuteAsync_AutoMarksTraceabilityNA_ForChoreOrDocumentationIssues()
    {
        var issue = Issue(620, "[Chore] Docs tidy", "Context\nTidy docs.", labels: new[] { "type:chore", "domain:documentation" });
        var operation = new OpenPullRequestOperation(new RecordingIssueService(issue), new RecordingPullRequestService(), new RecordingProjectService());

        var result = await operation.ExecuteAsync(Command(620), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains("Trace IDs: N/A", result.Value!.GeneratedBody);
        Assert.DoesNotContain(result.Value.ManualVerificationRequired, item => item.Contains("Trace IDs missing"));
        Assert.DoesNotContain(result.Value.ManualVerificationRequired, item => item.Contains("Validation expectations missing"));
    }

    [Fact]
    public async Task ExecuteAsync_ParsesValidation_FromValidationSection()
    {
        var issue = Issue(
            number: 630,
            title: "[Feature] Validation section",
            body: "Feature summary\nDo it.\n\nTrace IDs: TRC-V\n\n## Validation\n\nUnit tests via dotnet test.",
            labels: new[] { "type:feature", "domain:booking" });
        var operation = new OpenPullRequestOperation(new RecordingIssueService(issue), new RecordingPullRequestService(), new RecordingProjectService());

        var result = await operation.ExecuteAsync(Command(630), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(result.Value!.ManualVerificationRequired, item => item.Contains("Validation expectations missing"));
        Assert.Contains("Unit tests via dotnet test.", result.Value.GeneratedBody);
    }

    private static OpenPullRequestCommand Command(int issueNumber) =>
        new(Repository, "codex/test", "main", issueNumber, new FlowOSPullRequestTemplateDefinition());

    private static GitHubIssueDetails Issue(
        int number,
        string title,
        string body,
        IReadOnlyList<string>? labels = null,
        IReadOnlyList<GitHubProjectItemInfo>? projectItems = null) =>
        new(
            number,
            new GitHubNodeId($"issue-{number}"),
            title,
            body,
            "OPEN",
            (labels ?? Array.Empty<string>()).Select(label => new GitHubLabelInfo(label, "ededed", null)).ToArray(),
            new GitHubMilestoneInfo("M1 - Core Operations MVP", null, "OPEN", null),
            Array.Empty<string>(),
            Repository,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            "tester",
            projectItems ?? Array.Empty<GitHubProjectItemInfo>());

    private static GitHubProjectItemInfo ProjectItem(string title, IReadOnlyDictionary<string, string> fields) =>
        new("item-1", title, fields);

    private sealed class RecordingIssueService : IGitHubIssueService
    {
        private readonly GitHubIssueDetails _issue;

        public RecordingIssueService(GitHubIssueDetails issue)
        {
            _issue = issue;
        }

        public IReadOnlyList<string> AppliedLabels { get; private set; } = Array.Empty<string>();
        public string? AppliedMilestone { get; private set; }

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
            => Task.FromResult(Result<GitHubIssueDetails>.Success(_issue));

        public Task<Result> AddLabelsAsync(GitHubRepositoryRef repository, GitHubNodeId issueId, IEnumerable<string> labelNames, CancellationToken cancellationToken)
        {
            AppliedLabels = labelNames.ToArray();
            return Task.FromResult(Result.Success());
        }

        public Task<Result> SetMilestoneAsync(GitHubNodeId issueId, GitHubRepositoryRef repository, string milestoneTitle, CancellationToken cancellationToken)
        {
            AppliedMilestone = milestoneTitle;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef repository, string title, string body, IEnumerable<string>? labels, string? milestoneTitle, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result> AddSubIssueAsync(GitHubNodeId parentId, GitHubNodeId childId, bool dryRun, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> UpdateIssueBodyAsync(GitHubNodeId issueId, string body, bool dryRun, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repository, string label, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repository, int issueNumber, string labelName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<long>> PostCommentAsync(GitHubRepositoryRef repository, int issueNumber, string body, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result> UpdateCommentAsync(GitHubRepositoryRef repository, long commentId, string body, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef repository, int issueNumber, string marker, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef r, string[]? states, CancellationToken c) => throw new NotSupportedException();
    }

    private sealed class RecordingProjectService : IGitHubProjectService
    {
        public List<string> AddCalls { get; } = [];
        public List<(string ItemId, string FieldName, string Value)> SetFieldCalls { get; } = [];

        public Task<Result<string>> AddItemToProjectAsync(GitHubProjectRef project, GitHubNodeId itemNodeId, CancellationToken cancellationToken)
        {
            AddCalls.Add(project.Title);
            return Task.FromResult(Result<string>.Success("PVTI_PR_1"));
        }

        public Task<Result> SetProjectFieldValueAsync(string projectItemId, string fieldName, string value, CancellationToken cancellationToken)
        {
            SetFieldCalls.Add((projectItemId, fieldName, value));
            return Task.FromResult(Result.Success());
        }

        public Task<Result<GitHubProjectRef>> ResolveProjectAsync(string owner, string projectTitle, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectFieldDefinition>>> ListProjectFieldsAsync(GitHubProjectRef project, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<GitHubProjectIssueItemInfo>>> ListIssueProjectItemsAsync(GitHubProjectRef project, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result> ValidateProjectAssignmentAsync(GitHubRepositoryRef repository, int issueNumber, string requiredProjectTitle, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<Result<bool>> CheckProjectWriteCapabilityAsync(GitHubProjectRef project, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class RecordingPullRequestService : IGitHubPullRequestService
    {
        public string? CreatedBody { get; private set; }

        public Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef repository, string title, string head, string @base, string body, CancellationToken cancellationToken)
        {
            CreatedBody = body;
            return Task.FromResult(Result<(int Number, string Url)>.Success((900, "https://github.com/org/repo/pull/900")));
        }

        public Task<Result<GitHubPullRequestDetails>> GetPullRequestAsync(GitHubRepositoryRef repository, int pullRequestNumber, CancellationToken cancellationToken)
            => Task.FromResult(Result<GitHubPullRequestDetails>.Success(new GitHubPullRequestDetails(
                pullRequestNumber,
                new GitHubNodeId($"pr-{pullRequestNumber}"),
                "PR",
                CreatedBody ?? string.Empty,
                "OPEN",
                Array.Empty<GitHubLabelInfo>(),
                null,
                Array.Empty<GitHubRepositoryRef>(),
                repository,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow,
                "tester",
                Array.Empty<GitHubProjectItemInfo>(),
                Array.Empty<GitHubIssueRef>())));

        public Task<Result<FlowOSPullRequestEvidence>> GeneratePullRequestEvidenceAsync(GitHubPullRequestDetails pullRequestDetails, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
