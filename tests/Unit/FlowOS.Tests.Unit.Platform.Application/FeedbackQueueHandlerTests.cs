using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class FeedbackQueueHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    private static async Task<FeedbackSubmission> AddAsync(
        FakeFeedbackSubmissionRepository repository, string message, DateTimeOffset at, string? email = "you@example.com")
    {
        var submission = FeedbackSubmission.Capture("Margaret", email, message, null, at);
        await repository.AddAsync(submission, CancellationToken.None);
        return submission;
    }

    [Fact]
    public async Task Start_MovesNewToInProgress_AndSaves()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        var handler = new StartFeedbackSubmissionHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(new StartFeedbackSubmissionCommand(submission.Id, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(FeedbackSubmissionStatus.InProgress, submission.Status);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task Start_Throws_WhenSubmissionNotFound()
    {
        var handler = new StartFeedbackSubmissionHandler(
            new FakeFeedbackSubmissionRepository(), new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new StartFeedbackSubmissionCommand(FeedbackSubmissionId.New(), TestOperator.Context, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("feedback.not_found", ex.Message);
    }

    [Fact]
    public async Task Start_DoesNotSave_WhenTheTransitionIsRefused()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        submission.Start();
        var handler = new StartFeedbackSubmissionHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new StartFeedbackSubmissionCommand(submission.Id, TestOperator.Context, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("feedback.invalid_transition", ex.Message);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task Resolve_MarksResolved_RecordsOperator_AndSaves()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        var handler = new ResolveFeedbackSubmissionHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(
            new ResolveFeedbackSubmissionCommand(submission.Id, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(FeedbackSubmissionStatus.Resolved, submission.Status);
        Assert.Equal(TestOperator.Context.Actor, submission.ResolvedBy);
        Assert.NotNull(submission.ResolvedAtUtc);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task LinkIssue_StoresTheNumber_AuditsIt_AndSaves()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        var audit = new RecordingOperatorAuditRepository();
        var handler = new LinkFeedbackSubmissionIssueHandler(repository, new OperatorAuditTrail(audit));

        await handler.HandleAsync(
            new LinkFeedbackSubmissionIssueCommand(submission.Id, 6931, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        Assert.Equal(6931, submission.LinkedIssueNumber);
        Assert.Equal(FeedbackSubmissionStatus.Planned, submission.Status);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task LinkIssue_NullClearsTheLink()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        var handler = new LinkFeedbackSubmissionIssueHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));
        await handler.HandleAsync(
            new LinkFeedbackSubmissionIssueCommand(submission.Id, 7, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        await handler.HandleAsync(
            new LinkFeedbackSubmissionIssueCommand(submission.Id, null, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        Assert.Null(submission.LinkedIssueNumber);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task LinkIssue_RefusesANonPositiveNumber_AndDoesNotSave(int number)
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        var handler = new LinkFeedbackSubmissionIssueHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new LinkFeedbackSubmissionIssueCommand(submission.Id, number, TestOperator.Context, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("feedback.issue_number_invalid", ex.Message);
        Assert.Null(submission.LinkedIssueNumber);
        Assert.Equal(0, repository.SaveCount);
    }

    [Fact]
    public async Task LinkIssue_OnAResolvedMessage_IsRefused_SoTheLinkAReleaseReadsCannotChange()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        submission.LinkIssue(42);
        submission.Resolve(Operator, Now);
        var handler = new LinkFeedbackSubmissionIssueHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new LinkFeedbackSubmissionIssueCommand(submission.Id, 43, TestOperator.Context, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("feedback.invalid_transition", ex.Message);
        Assert.Equal(42, submission.LinkedIssueNumber);
    }

    [Fact]
    public async Task LinkIssue_Throws_WhenSubmissionNotFound()
    {
        var handler = new LinkFeedbackSubmissionIssueHandler(
            new FakeFeedbackSubmissionRepository(), new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new LinkFeedbackSubmissionIssueCommand(FeedbackSubmissionId.New(), 1, TestOperator.Context, "a reason for the audit"),
            CancellationToken.None));

        Assert.Equal("feedback.not_found", ex.Message);
    }

    [Fact]
    public async Task Queue_CarriesTheLinkedIssueNumber()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        submission.LinkIssue(6931);

        var queue = await new GetOpenFeedbackSubmissionsQueryHandler(repository)
            .HandleAsync(new GetOpenFeedbackSubmissionsQuery(), CancellationToken.None);

        Assert.Equal(6931, Assert.Single(queue).LinkedIssueNumber);
    }

    [Fact]
    public async Task Resolve_Throws_WhenSubmissionNotFound()
    {
        var handler = new ResolveFeedbackSubmissionHandler(
            new FakeFeedbackSubmissionRepository(), new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ResolveFeedbackSubmissionCommand(FeedbackSubmissionId.New(), TestOperator.Context, "a reason for the audit"),
            CancellationToken.None));

        Assert.Equal("feedback.not_found", ex.Message);
    }

    [Fact]
    public async Task Resolve_SecondOperatorOnAResolvedMessage_IsRefused_NotSilentlyOverwritten()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "It is broken", Now);
        var handler = new ResolveFeedbackSubmissionHandler(repository, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));
        var first = new OperatorContext(PlatformActorId.New());
        await handler.HandleAsync(
            new ResolveFeedbackSubmissionCommand(submission.Id, first, "a reason for the audit"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ResolveFeedbackSubmissionCommand(submission.Id, new OperatorContext(PlatformActorId.New()), "a reason for the audit"), CancellationToken.None));

        Assert.Equal("feedback.invalid_transition", ex.Message);
        Assert.Equal(first.Actor, submission.ResolvedBy);
    }

    [Fact]
    public async Task Queue_ListsNewAndInProgress_OldestFirst_AndOmitsResolved()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var newest = await AddAsync(repository, "newest", Now.AddDays(-1));
        var oldest = await AddAsync(repository, "oldest", Now.AddDays(-9));
        var working = await AddAsync(repository, "in progress", Now.AddDays(-5));
        working.Start();
        var done = await AddAsync(repository, "done", Now.AddDays(-7));
        done.Resolve(Operator, Now);
        var handler = new GetOpenFeedbackSubmissionsQueryHandler(repository);

        var queue = await handler.HandleAsync(new GetOpenFeedbackSubmissionsQuery(), CancellationToken.None);

        Assert.Equal(["oldest", "in progress", "newest"], queue.Select(i => i.Message));
        Assert.Equal(FeedbackSubmissionStatus.InProgress, queue[1].Status);
        Assert.DoesNotContain(queue, i => i.Id == done.Id.Value);
        Assert.Equal(oldest.Id.Value, queue[0].Id);
        Assert.Equal(newest.Id.Value, queue[2].Id);
    }

    [Fact]
    public async Task Queue_KeepsAnAnonymousSenderAnonymous()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = FeedbackSubmission.Capture(null, null, "No contact left", null, Now);
        await repository.AddAsync(submission, CancellationToken.None);
        var handler = new GetOpenFeedbackSubmissionsQueryHandler(repository);

        var queue = await handler.HandleAsync(new GetOpenFeedbackSubmissionsQuery(), CancellationToken.None);

        var item = Assert.Single(queue);
        Assert.Null(item.Name);
        Assert.Null(item.Email);
    }
    [Fact]
    public async Task Count_CountsNewAndInProgress_AndNotResolved()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        await AddAsync(repository, "new", Now);
        var working = await AddAsync(repository, "working", Now);
        working.Start();
        var done = await AddAsync(repository, "done", Now);
        done.Resolve(Operator, Now);
        var handler = new CountOpenFeedbackSubmissionsQueryHandler(repository);

        var open = await handler.HandleAsync(new CountOpenFeedbackSubmissionsQuery(), CancellationToken.None);

        Assert.Equal(2, open);
    }

    [Fact]
    public async Task Count_IsCappedAtTheQueueBound_SoItReadsAsALowerBound()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        for (var i = 0; i < GetOpenFeedbackSubmissionsQueryHandler.Limit + 5; i++)
            await AddAsync(repository, $"message {i}", Now);
        var handler = new CountOpenFeedbackSubmissionsQueryHandler(repository);

        var open = await handler.HandleAsync(new CountOpenFeedbackSubmissionsQuery(), CancellationToken.None);

        Assert.Equal(GetOpenFeedbackSubmissionsQueryHandler.Limit, open);
    }

    // DEC-306 (#7560): a blank reason is refused BEFORE anything changes, and nothing is audited.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Start_WithoutAReason_IsRefused_LeavesTheMessageNew_AndWritesNoEntry(string? reason)
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = await AddAsync(repository, "Something looks broken", Now);
        var audit = new RecordingOperatorAuditRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new StartFeedbackSubmissionHandler(repository, audit.Trail()).HandleAsync(
                new StartFeedbackSubmissionCommand(submission.Id, TestOperator.Context, reason!), CancellationToken.None));

        Assert.Equal("platform.audit_reason_required", ex.Message);
        Assert.Equal(FeedbackSubmissionStatus.New, submission.Status);
        Assert.Empty(audit.Entries);
    }
}
