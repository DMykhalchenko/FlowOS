// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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
/// DEC-306 (#7560) — the «було → стало» of an audit entry survives the database: a jsonb document next to the row, read back with the entry, and
/// absent (not an error) on an entry that never had one. An in-memory provider cannot say whether the column maps.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class OperatorAuditChangesPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-7560");

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_audit_changes_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(new DbContextOptionsBuilder<PlatformDbContext>()
        .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
        .Options);

    [Fact]
    public async Task ASuspension_StoresItsStatusChange_AndReadsItBack()
    {
        var id = new TenantId(Guid.NewGuid());
        await using (var seed = Db())
        {
            seed.Tenants.Add(Tenant.Create(id, "Audit Changes", "audit-changes-" + Guid.NewGuid().ToString("N")[..8]));
            await seed.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            await new SuspendTenantHandler(new TenantRepository(db), new OperatorAuditTrail(new OperatorAuditRepository(db)))
                .HandleAsync(new SuspendTenantCommand(id, Operator, "non-payment"), default);
        }

        await using var read = Db();
        var entry = Assert.Single(await new OperatorAuditRepository(read).ListAsync(new OperatorAuditFilter(SubjectId: id.Value), 0, 10, default));

        var change = Assert.Single(entry.Changes);
        Assert.Equal((OperatorAuditFields.TenantStatus, "Active", "Suspended"), (change.Field, change.Before, change.After));
        Assert.Equal("non-payment", entry.Reason);
    }

    [Fact]
    public async Task AnEntryWithNoChanges_ReadsBackEmpty_NotAnError()
    {
        var subject = Guid.NewGuid();
        await using (var db = Db())
        {
            new OperatorAuditRepository(db).Add(OperatorAuditEntry.RecordOpen(
                Operator.Actor, OperatorAuditActions.UsersOpen, OperatorAuditSubjectKind.User, subject, null, null, new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.Zero)));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var entry = Assert.Single(await new OperatorAuditRepository(read).ListAsync(new OperatorAuditFilter(SubjectId: subject), 0, 10, default));

        Assert.Empty(entry.Changes);
    }
}
