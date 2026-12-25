// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Audit;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #5971 — "an entry is written in the SAME transaction as the change it records", against a real database
/// because an in-memory fake cannot roll anything back. Two claims: a committed change and its entry arrive
/// together, and a change that fails to commit leaves NO entry behind — not a half-written pair.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class OperatorAuditTransactionTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-tx");

    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_audit_tx_{Guid.NewGuid():N}";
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

    private static SuspendTenantHandler Handler(PlatformDbContext db)
        => new(new TenantRepository(db), new OperatorAuditTrail(new OperatorAuditRepository(db)));

    private async Task<TenantId> SeedTenantAsync(string slug)
    {
        var id = new TenantId(Guid.NewGuid());
        await using var db = Db();
        db.Tenants.Add(Tenant.Create(id, "Studio", slug));
        await db.SaveChangesAsync();
        return id;
    }

    [Fact]
    public async Task ACommittedSuspension_AndItsEntry_ArriveTogether()
    {
        var id = await SeedTenantAsync($"a-{Guid.NewGuid():N}"[..20]);

        await using (var db = Db())
            await Handler(db).HandleAsync(new SuspendTenantCommand(id, Operator, "non-payment"), default);

        await using var read = Db();
        Assert.Equal(TenantStatus.Suspended, (await read.Tenants.SingleAsync(t => t.Id == id)).Status);
        var entry = await read.Set<OperatorAuditEntry>().SingleAsync(e => e.SubjectId == id.Value);
        Assert.Equal(Operator.Actor, entry.ActorId);
        Assert.Equal(OperatorAuditActions.TenantsSuspend, entry.Action);
        Assert.Equal("non-payment", entry.Reason);
        Assert.Equal(id.Value, entry.SubjectStudioId);
        Assert.Equal("corr-tx", entry.CorrelationId);
    }

    [Fact]
    public async Task AChangeThatFailsToCommit_LeavesNoEntryBehind()
    {
        var taken = $"taken-{Guid.NewGuid():N}"[..20];
        await SeedTenantAsync(taken);
        var id = await SeedTenantAsync($"b-{Guid.NewGuid():N}"[..20]);

        await using (var db = Db())
        {
            // The entry is staged in the same context as a change the database will refuse: the slug is unique.
            var tenant = await db.Tenants.SingleAsync(t => t.Id == id);
            new OperatorAuditTrail(new OperatorAuditRepository(db)).StageChange(
                Operator, OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, id.Value, id.Value, "x");
            tenant.ChangeSlug(taken);

            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using var read = Db();
        Assert.Empty(await read.Set<OperatorAuditEntry>().Where(e => e.SubjectId == id.Value).ToListAsync());
    }

    [Fact]
    public async Task ARefusedSuspension_WritesNoEntry()
    {
        await using var db = Db();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(db).HandleAsync(
            new SuspendTenantCommand(new TenantId(Guid.NewGuid()), Operator, "x"), default));

        await using var read = Db();
        Assert.Empty(await read.Set<OperatorAuditEntry>().ToListAsync());
    }

    [Fact]
    public async Task ARedeliveredOutboxEvent_WritesOneEntry_NotTwo()
    {
        var sourceEvent = Guid.NewGuid();
        var subject = Guid.NewGuid();

        for (var delivery = 0; delivery < 2; delivery++)
        {
            await using var db = Db();
            await new OperatorAuditTrail(new OperatorAuditRepository(db)).RecordChangeFromEventAsync(
                Operator, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument,
                subject, null, null, sourceEvent, DateTimeOffset.UtcNow, default);
        }

        await using var read = Db();
        Assert.Single(await read.Set<OperatorAuditEntry>().Where(e => e.SourceEventId == sourceEvent).ToListAsync());
    }

    [Fact]
    public async Task TheDatabaseItself_RefusesASecondEntryForTheSameSourceEvent()
    {
        var sourceEvent = Guid.NewGuid();
        await using (var db = Db())
        {
            db.Add(OperatorAuditEntry.RecordChange(
                Operator.Actor, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument,
                Guid.NewGuid(), null, "a reason", null, DateTimeOffset.UtcNow, sourceEvent));
            await db.SaveChangesAsync();
        }

        // The application-level check is a courtesy; the unique index is what holds under a concurrent redelivery.
        await using var second = Db();
        second.Add(OperatorAuditEntry.RecordChange(
            Operator.Actor, OperatorAuditActions.LegalPublish, OperatorAuditSubjectKind.LegalDocument,
            Guid.NewGuid(), null, "a reason", null, DateTimeOffset.UtcNow, sourceEvent));
        await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task ARetentionSweep_DeletesOnlyExpiredEntries_AndRecordsItself()
    {
        var old = DateTimeOffset.UtcNow.AddDays(-800);
        var fresh = DateTimeOffset.UtcNow.AddDays(-10);
        Guid oldId, freshId;
        await using (var db = Db())
        {
            var oldEntry = OperatorAuditEntry.RecordChange(
                Operator.Actor, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio, Guid.NewGuid(), null, "a reason", null, old);
            var freshEntry = OperatorAuditEntry.RecordChange(
                Operator.Actor, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio, Guid.NewGuid(), null, "a reason", null, fresh);
            oldId = oldEntry.Id;
            freshId = freshEntry.Id;
            db.AddRange(oldEntry, freshEntry);
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            var deleted = await new PurgeExpiredOperatorAuditEntriesHandler(new OperatorAuditRepository(db))
                .HandleAsync(DateTimeOffset.UtcNow, default);
            Assert.True(deleted >= 1);
        }

        await using var read = Db();
        Assert.Null(await read.Set<OperatorAuditEntry>().FindAsync(oldId));
        Assert.NotNull(await read.Set<OperatorAuditEntry>().FindAsync(freshId));
        Assert.Contains(
            await read.Set<OperatorAuditEntry>().Where(e => e.Action == OperatorAuditActions.RetentionSweep).ToListAsync(),
            e => e.ActorId == OperatorAuditEntry.SystemActor);
    }
}
