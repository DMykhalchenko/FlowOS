// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Outbox;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Infrastructure.Audit;
using FlowOS.Modules.Platform.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #5987 — <see cref="OutboxAdminRepository"/> and <see cref="RequeueOutboxMessageHandler"/> against a
/// real database. Filed post-merge (issue #5987 comment, 2026-09-22): the EF query
/// (<c>ListStuckAsync</c>/<c>TryStageRequeueAsync</c>) shipped with only a fake-repository unit suite,
/// so its query translation and the requeue-plus-audit transaction were never proven against Postgres.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class OutboxAdminRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-5987");

    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_outbox_admin_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .AddInterceptors(_interceptor)
            .Options;

    private PlatformDbContext Db() => new(Options());

    private static OutboxAdminRepository Repository(PlatformDbContext db, params IOutboxEventHandler[] handlers) =>
        new(db, new OutboxRequeueSafetyRegistry(handlers));

    private async Task<Guid> SeedMessageAsync(
        string eventType, int attempts, bool handled = false, string? payload = null, TenantId? tenantId = null)
    {
        await using var db = Db();
        var message = OutboxMessage.For(tenantId, eventType, payload ?? "{}", DateTimeOffset.UtcNow);
        for (var i = 0; i < attempts; i++)
            message.MarkFailed($"attempt {i + 1} failed");
        if (handled)
            message.MarkHandled(DateTimeOffset.UtcNow);

        db.Set<OutboxMessage>().Add(message);
        await db.SaveChangesAsync();
        return message.Id;
    }

    private sealed class FakeHandler(string eventType) : IOutboxEventHandler
    {
        public string EventType { get; } = eventType;
        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [RequeueUnsafe("test fixture — never actually invoked")]
    private sealed class UnsafeFakeHandler(string eventType) : IOutboxEventHandler
    {
        public string EventType { get; } = eventType;
        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task ListStuckAsync_ReturnsOnlyMessagesAtMaxAttempts_ExcludingBelowThresholdAndAlreadyHandled()
    {
        var stuck = await SeedMessageAsync("Booking.Created", OutboxDrainer.MaxAttempts);
        await SeedMessageAsync("Booking.Cancelled", OutboxDrainer.MaxAttempts - 1);
        await SeedMessageAsync("Booking.Opened", OutboxDrainer.MaxAttempts, handled: true);

        await using var db = Db();
        var stuckMessages = await Repository(db).ListStuckAsync(default);

        var result = Assert.Single(stuckMessages);
        Assert.Equal(stuck, result.Id);
        Assert.Equal("Booking.Created", result.EventType);
        Assert.Equal(OutboxDrainer.MaxAttempts, result.Attempts);
        Assert.Equal(OutboxDrainer.MaxAttempts, result.MaxAttempts);
    }

    [Fact]
    public async Task ListStuckAsync_OrdersByEventType_ThenByAttemptsDescending()
    {
        await SeedMessageAsync("Zeta.Event", OutboxDrainer.MaxAttempts);
        await SeedMessageAsync("Alpha.Event", OutboxDrainer.MaxAttempts + 2);
        await SeedMessageAsync("Alpha.Event", OutboxDrainer.MaxAttempts);

        await using var db = Db();
        var stuckMessages = await Repository(db).ListStuckAsync(default);

        Assert.Equal(
            [("Alpha.Event", OutboxDrainer.MaxAttempts + 2), ("Alpha.Event", OutboxDrainer.MaxAttempts), ("Zeta.Event", OutboxDrainer.MaxAttempts)],
            stuckMessages.Select(m => (m.EventType, m.Attempts)));
    }

    [Fact]
    public async Task ListStuckAsync_CarriesLastError_TenantId_AndSubjectIdExtractedFromThePayload()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var subject = Guid.NewGuid();
        await SeedMessageAsync(
            "Booking.Created", OutboxDrainer.MaxAttempts,
            payload: $$"""{"TenantId":"{{tenant.Value}}","BookingId":"{{subject}}"}""",
            tenantId: tenant);

        await using var db = Db();
        var result = Assert.Single(await Repository(db).ListStuckAsync(default));

        Assert.Equal("attempt 5 failed", result.LastError);
        Assert.Equal(tenant.Value, result.TenantId);
        Assert.Equal(subject, result.SubjectId);
    }

    [Fact]
    public async Task ListStuckAsync_ReportsTheCurrentSubscribers_FromTheSafetyRegistry_EmptyWhenNoneRegistered()
    {
        await SeedMessageAsync("Booking.Created", OutboxDrainer.MaxAttempts);
        await SeedMessageAsync("Nobody.Subscribes", OutboxDrainer.MaxAttempts);

        await using var db = Db();
        var repository = Repository(db, new FakeHandler("Booking.Created"), new UnsafeFakeHandler("Booking.Created"));
        var stuckMessages = await repository.ListStuckAsync(default);

        Assert.Equal(
            [nameof(FakeHandler), nameof(UnsafeFakeHandler)],
            stuckMessages.Single(m => m.EventType == "Booking.Created").Subscribers.OrderBy(s => s));
        Assert.Empty(stuckMessages.Single(m => m.EventType == "Nobody.Subscribes").Subscribers);
    }

    [Fact]
    public async Task TryStageRequeueAsync_UnknownMessage_ReturnsNotFound()
    {
        await using var db = Db();
        Assert.Equal(OutboxRequeueOutcome.NotFound, await Repository(db).TryStageRequeueAsync(Guid.NewGuid(), default));
    }

    [Theory]
    [InlineData(OutboxDrainer.MaxAttempts - 1, false)]
    [InlineData(OutboxDrainer.MaxAttempts, true)]
    public async Task TryStageRequeueAsync_NotYetStuck_OrAlreadyHandled_ReturnsNotStuck(int attempts, bool handled)
    {
        var id = await SeedMessageAsync("Booking.Created", attempts, handled);

        await using var db = Db();
        Assert.Equal(OutboxRequeueOutcome.NotStuck, await Repository(db).TryStageRequeueAsync(id, default));
    }

    [Fact]
    public async Task TryStageRequeueAsync_AMessageWithAnUnsafeSubscriber_RefusesTheRequeue()
    {
        var id = await SeedMessageAsync("Booking.Created", OutboxDrainer.MaxAttempts);

        await using var db = Db();
        var repository = Repository(db, new UnsafeFakeHandler("Booking.Created"));
        Assert.Equal(OutboxRequeueOutcome.UnsafeSubscriber, await repository.TryStageRequeueAsync(id, default));
    }

    [Fact]
    public async Task TryStageRequeueAsync_Staged_ResetsAttemptsAndMarksRequeued_OnlyAfterSaveChangesAsync()
    {
        var id = await SeedMessageAsync("Booking.Created", OutboxDrainer.MaxAttempts);

        await using var db = Db();
        var repository = Repository(db, new FakeHandler("Booking.Created"));
        Assert.Equal(OutboxRequeueOutcome.Staged, await repository.TryStageRequeueAsync(id, default));

        // TryStageRequeueAsync only STAGES the change — it must not have committed on its own.
        await using (var unrelated = Db())
        {
            var stillStuck = await unrelated.Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == id);
            Assert.Equal(OutboxDrainer.MaxAttempts, stillStuck.Attempts);
        }

        await repository.SaveChangesAsync(default);

        await using var after = Db();
        var requeued = await after.Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == id);
        Assert.Equal(0, requeued.Attempts);
        Assert.Null(requeued.LastError);
        Assert.True(requeued.WasRequeued);
        Assert.Null(requeued.HandledAtUtc);
    }

    [Fact]
    public async Task RequeueOutboxMessageHandler_CommitsTheAuditEntry_InTheSameTransactionAsTheRequeue()
    {
        var id = await SeedMessageAsync("Booking.Created", OutboxDrainer.MaxAttempts);

        await using var db = Db();
        var handler = new RequeueOutboxMessageHandler(
            Repository(db, new FakeHandler("Booking.Created")),
            new OperatorAuditTrail(new OperatorAuditRepository(db)));

        await handler.RequeueAsync(new RequeueOutboxMessageCommand(Operator, id, "number fixed by the owner"), default);

        await using var verify = Db();
        var requeued = await verify.Set<OutboxMessage>().AsNoTracking().SingleAsync(m => m.Id == id);
        Assert.True(requeued.WasRequeued);

        var entry = Assert.Single(await new OperatorAuditRepository(verify)
            .ListAsync(new OperatorAuditFilter(SubjectId: id), 0, 10, default));
        Assert.Equal(OperatorAuditActions.OutboxRequeue, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.OutboxMessage, entry.SubjectKind);
        Assert.Equal(Operator.Actor, entry.ActorId);
    }

    [Fact]
    public async Task RequeueOutboxMessageHandler_AnUnsafeSubscriber_ThrowsAndWritesNoAuditEntry()
    {
        var id = await SeedMessageAsync("Booking.Created", OutboxDrainer.MaxAttempts);

        await using var db = Db();
        var handler = new RequeueOutboxMessageHandler(
            Repository(db, new UnsafeFakeHandler("Booking.Created")),
            new OperatorAuditTrail(new OperatorAuditRepository(db)));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.RequeueAsync(new RequeueOutboxMessageCommand(Operator, id, "number fixed by the owner"), default));

        await using var verify = Db();
        Assert.Empty(await new OperatorAuditRepository(verify)
            .ListAsync(new OperatorAuditFilter(SubjectId: id), 0, 10, default));
    }
}
