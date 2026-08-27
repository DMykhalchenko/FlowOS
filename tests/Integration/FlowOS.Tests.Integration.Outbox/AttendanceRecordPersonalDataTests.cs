// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4639 — the claim under test: marking attendance projects a record filed under the attending
// CLIENT, in the aggregate's own transaction, and the projection is tenant-scoped like every other
// PersonalDataRecord (same shape PersonalDataProjectionTests already proves for CRM/Relationships).
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class AttendanceRecordPersonalDataTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public AttendanceRecordPersonalDataTests(OutboxFixture db) => _db = db;

    // MigrationsHistoryTable pinned to the "attendance" schema, matching OutboxFixture.InitializeAsync
    // and production (AttendanceInfrastructureExtensions) — see the comment there for why the bare
    // default collides with CRM's identically-named first migration.
    private AttendanceDbContext Attendance() => new(new DbContextOptionsBuilder<AttendanceDbContext>()
        .UseNpgsql(_db.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance"))
        .AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private async Task<List<PersonalDataRecord>> RecordsForAsync(TenantId tenant)
    {
        await using var log = Log();
        return await log.PersonalDataRecords
            .Where(r => r.SubjectTenantId == tenant)
            .OrderBy(r => r.Id)
            .ToListAsync();
    }

    [Fact]
    public async Task MarkPresent_ProjectsARecord_FiledUnderTheAttendingClient()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = new ClientId(Guid.NewGuid());
        var bookingId = BookingId.New();

        await using (var db = Attendance())
        {
            var record = AttendanceRecord.Create(tenant, bookingId, client);
            record.MarkPresent();
            db.AttendanceRecords.Add(record);
            await db.SaveChangesAsync();
        }

        var stored = Assert.Single(await RecordsForAsync(tenant));
        Assert.Equal("attendance.attendance_record", stored.Section);
        Assert.Equal(PersonalDataSubjectKind.Client, stored.SubjectKind);
        Assert.Equal(client.Value, stored.SubjectId);
        Assert.Equal(tenant, stored.SubjectTenantId);
        Assert.Equal(PersonalDataRecordOrigin.Event, stored.Origin);
    }

    // The whole reason the field is on the event and not derived elsewhere: two tenants marking their
    // own bookings present must file under their OWN client, in their OWN tenant, never crossing.
    [Fact]
    public async Task MarkPresent_AcrossTwoTenants_FilesEachRecordUnderItsOwnTenant()
    {
        var tenantA = new TenantId(Guid.NewGuid());
        var tenantB = new TenantId(Guid.NewGuid());
        var clientA = new ClientId(Guid.NewGuid());
        var clientB = new ClientId(Guid.NewGuid());

        await using (var db = Attendance())
        {
            var recordA = AttendanceRecord.Create(tenantA, BookingId.New(), clientA);
            recordA.MarkPresent();
            db.AttendanceRecords.Add(recordA);

            var recordB = AttendanceRecord.Create(tenantB, BookingId.New(), clientB);
            recordB.MarkPresent();
            db.AttendanceRecords.Add(recordB);

            await db.SaveChangesAsync();
        }

        var recordsA = await RecordsForAsync(tenantA);
        var recordsB = await RecordsForAsync(tenantB);

        Assert.Equal(clientA.Value, Assert.Single(recordsA).SubjectId);
        Assert.Equal(clientB.Value, Assert.Single(recordsB).SubjectId);
    }

    // Rows backfilled before this column existed carry ClientId = default (see the migration), which
    // Describe reports as PersonalDataSubject.IsUnknown — the interceptor must drop those, not file
    // them under an empty client.
    [Fact]
    public async Task MarkPresent_WithNoResolvableClient_ProjectsNothing()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Attendance())
        {
            var record = AttendanceRecord.Create(tenant, BookingId.New(), default);
            record.MarkPresent();
            db.AttendanceRecords.Add(record);
            await db.SaveChangesAsync();
        }

        Assert.Empty(await RecordsForAsync(tenant));
    }
}
