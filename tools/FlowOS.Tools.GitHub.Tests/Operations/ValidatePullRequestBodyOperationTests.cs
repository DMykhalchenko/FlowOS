using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class ValidatePullRequestBodyOperationTests
{
    private static readonly GitHubRepositoryRef Repository = new("org", "repo");

    private static FlowOSPullRequestTemplateDefinition BuildTemplate() =>
        new()
        {
            Sections = new[] { "Summary", "Related Issues", "Scope / Impact", "Validation", "Traceability", "Notes" },
            RequiredSections = new[] { "Summary", "Related Issues", "Scope / Impact", "Validation", "Traceability" },
        };

    [Fact]
    public async Task ExecuteAsync_PassesClean_WhenBodyIsCompliant()
    {
        var body = """
            ## Summary

            Implement feature.

            ## Related Issues

            Closes #10

            ## Scope / Impact

            - [ ] Tenant boundaries reviewed

            ## Validation

            - [ ] Tests pass
            - Commands run / reason not run: dotnet test

            ## Traceability

            - Trace IDs: TRC-001
            """;

        var result = await ExecuteAsync(body);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.Pipeline.ExitCode);
    }

    [Fact]
    public async Task ExecuteAsync_ReportsViolation_WhenCommandsRunLineMissing()
    {
        var body = """
            ## Summary

            Implement feature.

            ## Related Issues

            Closes #10

            ## Scope / Impact

            - [ ] Tenant boundaries reviewed

            ## Validation

            - [ ] Tests pass

            ## Traceability

            - Trace IDs: TRC-001
            """;

        var result = await ExecuteAsync(body);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(0, result.Value!.Pipeline.ExitCode);
        Assert.Contains(result.Value.Pipeline.ManualOnly, f => f.Code == "MissingCommandsRunLine");
    }

    [Fact]
    public async Task ExecuteAsync_ReportsViolation_WhenTraceIdsMissing()
    {
        var body = """
            ## Summary

            Implement feature.

            ## Related Issues

            Closes #10

            ## Scope / Impact

            - [ ] Tenant boundaries reviewed

            ## Validation

            - Commands run / reason not run: none

            ## Traceability

            No trace IDs available.
            """;

        var result = await ExecuteAsync(body);

        Assert.True(result.IsSuccess);
        Assert.Contains(result.Value!.Pipeline.ManualOnly, f => f.Code == "MissingTraceIds");
    }

    [Fact]
    public async Task ExecuteAsync_ReportsViolation_WhenIssueLinkMissing()
    {
        var body = """
            ## Summary

            Implement feature.

            ## Related Issues

            No linked issue.

            ## Scope / Impact

            - [ ] Tenant boundaries reviewed

            ## Validation

            - Commands run / reason not run: none

            ## Traceability

            - Trace IDs: TRC-001
            """;

        var result = await ExecuteAsync(body);

        Assert.True(result.IsSuccess);
        Assert.Contains(result.Value!.Pipeline.ManualOnly, f => f.Code == "MissingIssueLink");
    }

    [Fact]
    public async Task ExecuteAsync_AcceptsBody_GeneratedByOpenPullRequestOperation()
    {
        var issue = BuildIssue(
            number: 248,
            title: "[Task] Enforce agent PR creation through issue-aware tooling",
            body: """
Parent relation: #247

Task objective
Implement issue-aware PR creation.

Definition of done for this task
- [ ] PR body follows template.

Trace IDs: TRC-GOV

Command/Query Scope: OpenPullRequestFromIssue
""");

        var openOp = new OpenPullRequestOperation(new StubIssueService(issue), new StubPullRequestService(), new StubProjectService());
        var openResult = await openOp.ExecuteAsync(
            new OpenPullRequestCommand(Repository, "feat/branch", "main", 248, new FlowOSPullRequestTemplateDefinition()),
            CancellationToken.None);

        Assert.True(openResult.IsSuccess);

        var generatedBody = openResult.Value!.GeneratedBody;
        var validateResult = await ExecuteAsync(generatedBody);

        Assert.True(validateResult.IsSuccess);
        Assert.Equal(0, validateResult.Value!.Pipeline.ExitCode);
    }

    private static Task<Result<ValidatePullRequestBodyReport>> ExecuteAsync(string body)
    {
        var pr = new GitHubPullRequestDetails(
            1,
            new GitHubNodeId("pr-1"),
            "Title",
            body,
            "OPEN",
            Array.Empty<GitHubLabelInfo>(),
            null,
            Array.Empty<GitHubRepositoryRef>(),
            Repository,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            "tester",
            Array.Empty<GitHubProjectItemInfo>(),
            Array.Empty<GitHubIssueRef>());

        var service = new StubPullRequestService(pr);
        var operation = new ValidatePullRequestBodyOperation(service);
        return operation.ExecuteAsync(new ValidatePullRequestBodyCommand(Repository, 1, BuildTemplate()), CancellationToken.None);
    }

    private static GitHubIssueDetails BuildIssue(int number, string title, string body) =>
        new(
            number,
            new GitHubNodeId($"issue-{number}"),
            title,
            body,
            "OPEN",
            Array.Empty<GitHubLabelInfo>(),
            new GitHubMilestoneInfo("M1 - Core Operations MVP", null, "OPEN", null),
            Array.Empty<string>(),
            Repository,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            "tester",
            Array.Empty<GitHubProjectItemInfo>());

    private sealed class StubIssueService : IGitHubIssueService
    {
        private readonly GitHubIssueDetails _issue;

        public StubIssueService(GitHubIssueDetails issue) => _issue = issue;

        public Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken)
            => Task.FromResult(Result<GitHubIssueDetails>.Success(_issue));

        public Task<Result> AddLabelsAsync(GitHubRepositoryRef repository, GitHubNodeId issueId, IEnumerable<string> labelNames, CancellationToken cancellationToken)
            => Task.FromResult(Result.Success());

        public Task<Result> SetMilestoneAsync(GitHubNodeId issueId, GitHubRepositoryRef repository, string milestoneTitle, CancellationToken cancellationToken)
            => Task.FromResult(Result.Success());

        public Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef repository, string title, string body, IEnumerable<string>? labels, string? milestoneTitle, CancellationToken cancellationToken)
            => throw new NotSupportedException();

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

    private sealed class StubPullRequestService : IGitHubPullRequestService
    {
        private readonly GitHubPullRequestDetails? _pr;

        public StubPullRequestService(GitHubPullRequestDetails? pr = null) => _pr = pr;

        public Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef repository, string title, string head, string @base, string body, CancellationToken cancellationToken)
            => Task.FromResult(Result<(int Number, string Url)>.Success((900, "https://github.com/org/repo/pull/900")));

        public Task<Result<GitHubPullRequestDetails>> GetPullRequestAsync(GitHubRepositoryRef repository, int pullRequestNumber, CancellationToken cancellationToken)
        {
            if (_pr is not null)
                return Task.FromResult(Result<GitHubPullRequestDetails>.Success(_pr));

            return Task.FromResult(Result<GitHubPullRequestDetails>.Success(new GitHubPullRequestDetails(
                pullRequestNumber,
                new GitHubNodeId($"pr-{pullRequestNumber}"),
                "PR",
                string.Empty,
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
        }

        public Task<Result<FlowOSPullRequestEvidence>> GeneratePullRequestEvidenceAsync(GitHubPullRequestDetails pullRequestDetails, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class StubProjectService : IGitHubProjectService
    {
        public Task<Result<string>> AddItemToProjectAsync(GitHubProjectRef project, GitHubNodeId itemNodeId, CancellationToken cancellationToken)
            => Task.FromResult(Result<string>.Success("PVTI_1"));

        public Task<Result> SetProjectFieldValueAsync(string projectItemId, string fieldName, string value, CancellationToken cancellationToken)
            => Task.FromResult(Result.Success());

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
}
