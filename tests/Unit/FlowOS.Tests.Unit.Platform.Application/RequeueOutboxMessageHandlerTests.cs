// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Outbox;
using FlowOS.Modules.Platform.Domain.Audit;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5987 — mirrors SubscriptionOperatorActionHandlerTests's shape: one audit entry staged and committed
// in the SAME SaveChangesAsync as the change (ADR-0022).
public sealed class RequeueOutboxMessageHandlerTests
{
    private static (RequeueOutboxMessageHandler Handler, FakeOutboxAdminRepository Repo, RecordingOperatorAuditRepository Audit) MakeHandler()
    {
        var repo = new FakeOutboxAdminRepository();
        var audit = new RecordingOperatorAuditRepository();
        return (new RequeueOutboxMessageHandler(repo, new OperatorAuditTrail(audit)), repo, audit);
    }

    [Fact]
    public async Task ANotFoundMessage_Throws_AndTouchesNeitherStateNorTheAudit()
    {
        var (handler, repo, audit) = MakeHandler();
        var messageId = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.RequeueAsync(new RequeueOutboxMessageCommand(TestOperator.Context, messageId, "number fixed by the owner"), CancellationToken.None));

        Assert.Equal("platform.outbox.not_found", ex.Message);
        Assert.Equal(0, repo.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task AMessageBelowMaxAttempts_ReadsAsNotStuck_AndTouchesNeitherStateNorTheAudit()
    {
        var (handler, repo, audit) = MakeHandler();
        var messageId = Guid.NewGuid();
        repo.Seed(messageId, attempts: 2, handledAtUtc: null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.RequeueAsync(new RequeueOutboxMessageCommand(TestOperator.Context, messageId, "number fixed by the owner"), CancellationToken.None));

        Assert.Equal("platform.outbox.not_stuck", ex.Message);
        Assert.Equal(0, repo.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task AnAlreadyHandledMessage_ReadsAsNotStuck()
    {
        var (handler, repo, audit) = MakeHandler();
        var messageId = Guid.NewGuid();
        repo.Seed(messageId, attempts: 5, handledAtUtc: DateTimeOffset.UtcNow);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.RequeueAsync(new RequeueOutboxMessageCommand(TestOperator.Context, messageId, "number fixed by the owner"), CancellationToken.None));

        Assert.Equal("platform.outbox.not_stuck", ex.Message);
        Assert.Equal(0, repo.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task AnUnsafeSubscriber_RefusesTheRequeue_AndTheMessageStaysUntouched()
    {
        var (handler, repo, audit) = MakeHandler();
        var messageId = Guid.NewGuid();
        repo.Seed(messageId, attempts: 5, handledAtUtc: null, unsafeToRequeue: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.RequeueAsync(new RequeueOutboxMessageCommand(TestOperator.Context, messageId, "number fixed by the owner"), CancellationToken.None));

        Assert.Equal("platform.outbox.requeue_unsafe_subscriber", ex.Message);
        Assert.Equal(0, repo.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.False(repo.WasRequeued(messageId));
        Assert.Equal(5, repo.AttemptsOf(messageId));
    }

    [Fact]
    public async Task AStuckMessage_IsRequeued_AndExactlyOneAuditEntryIsStagedAndCommittedTogether()
    {
        var (handler, repo, audit) = MakeHandler();
        var messageId = Guid.NewGuid();
        repo.Seed(messageId, attempts: 5, handledAtUtc: null);

        await handler.RequeueAsync(new RequeueOutboxMessageCommand(TestOperator.Context, messageId, "number fixed by the owner"), CancellationToken.None);

        Assert.True(repo.WasRequeued(messageId));
        Assert.Equal(0, repo.AttemptsOf(messageId));
        Assert.Null(repo.HandledAtUtcOf(messageId));

        Assert.Equal(1, repo.SaveCount);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.OutboxRequeue, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.OutboxMessage, entry.SubjectKind);
        Assert.Equal(messageId, entry.SubjectId);
        Assert.Null(entry.SubjectStudioId);
        Assert.Equal("number fixed by the owner", entry.Reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ARequeueWithoutAReason_IsRefused_BeforeAnythingIsStaged(string reason)
    {
        var (handler, repo, audit) = MakeHandler();
        var messageId = Guid.NewGuid();
        repo.Seed(messageId, attempts: 5, handledAtUtc: null);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.RequeueAsync(new RequeueOutboxMessageCommand(TestOperator.Context, messageId, reason), CancellationToken.None));

        Assert.Equal("platform.outbox.reason_required", refusal.Message);
        Assert.Equal(0, repo.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.False(repo.WasRequeued(messageId));
    }
}
