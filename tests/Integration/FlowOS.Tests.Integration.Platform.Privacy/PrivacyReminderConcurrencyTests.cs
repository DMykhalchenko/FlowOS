// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Audit;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>#13591 — two operators press «Нагадати простору» at the same moment; only one reminder may leave.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class PrivacyReminderConcurrencyTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-remind");

    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_remind_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(new DbContextOptionsBuilder<PlatformDbContext>()
        .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
        .AddInterceptors(_interceptor)
        .Options);

    private static RemindPrivacySpacesHandler Handler(IPrivacyRequestRepository repository, PlatformDbContext db)
        => new(repository, new OperatorAuditTrail(new OperatorAuditRepository(db)), TimeProvider.System);

    private static RemindPrivacySpacesCommand Remind(PrivacyRequest request)
        => new(request.Id, Operator, "operator", "space does not answer");

    private async Task<PrivacyRequest> SeedFoundDeletionAsync()
    {
        var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.AccountDeletion, TimeProvider.System.GetUtcNow());
        request.ConfirmIdentity("operator", TimeProvider.System.GetUtcNow());
        request.RecordFound("operator", TimeProvider.System.GetUtcNow());
        await using (var db = Db())
        {
            db.PrivacyRequests.Add(request);
            await db.SaveChangesAsync();
        }
        return request;
    }

    [Fact]
    public async Task TheSecondOfTwoSimultaneousReminders_IsRefused_AndLeavesNothingBehind()
    {
        var request = await SeedFoundDeletionAsync();
        var command = Remind(request);

        await using var late = Db();
        var lateRepository = new PrivacyRequestRepository(late);
        // The other operator's press runs whole between this load and this save.
        var racing = new AfterLoad(lateRepository, async () =>
        {
            await using var first = Db();
            await Handler(new PrivacyRequestRepository(first), first).HandleAsync(command, default);
        });

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(racing, late).HandleAsync(command, default));

        Assert.Equal("privacy.reminder_already_sent_today", refused.Message);
        await using var read = Db();
        Assert.Equal(1, await read.Set<OperatorAuditEntry>().CountAsync(e => e.SubjectId == request.Id.Value));
        Assert.Equal(1, await read.Set<OutboxMessage>().CountAsync(m => m.EventType == typeof(PrivacySpacesReminded).FullName));
    }

    [Fact]
    public async Task ACancellationThatRacesAReminder_IsRefused_AsTheReminderRefusesIt()
    {
        var request = await SeedFoundDeletionAsync();
        await using var late = Db();
        var racing = new AfterLoad(new PrivacyRequestRepository(late), async () =>
        {
            await using var first = Db();
            await Handler(new PrivacyRequestRepository(first), first).HandleAsync(Remind(request), default);
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => new CancelMyPrivacyRequestHandler(racing, TimeProvider.System)
            .HandleAsync(new CancelMyPrivacyRequestCommand(request.ActorId, request.Id), default));

        await using var read = Db();
        Assert.Equal(PrivacyRequestStatus.Requested, (await read.PrivacyRequests.SingleAsync(r => r.Id == request.Id)).Status);
    }

    private sealed class AfterLoad(PrivacyRequestRepository inner, Func<Task> meanwhile) : IPrivacyRequestRepository
    {
        private bool _raced;

        public async Task<PrivacyRequest?> FindByIdAsync(PrivacyRequestId id, CancellationToken cancellationToken)
        {
            var loaded = await inner.FindByIdAsync(id, cancellationToken);
            if (!_raced)
            {
                _raced = true;
                await meanwhile();
            }

            return loaded;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);

        public Task AddAsync(PrivacyRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PrivacyRequest?> FindOpenRequestAsync(PlatformActorId actorId, PrivacyRequestType requestType, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<PrivacyRequest>> GetAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(DateTimeOffset resolvedSince, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<UnalertedPrivacyRequest>> GetUnalertedAsync(DateTimeOffset alertedBefore, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<PrivacyRequestAwaitingEscalation>> GetAwaitingEscalationAsync(DateTimeOffset requestedBefore, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<OrphanedDataExportRequest>> GetOrphanedDataExportRequestsAsync(int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
