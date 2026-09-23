// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Attendance.Infrastructure.PlatformAdmin;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>
/// #6064 — the per-probe non-zero control, plus the CRM linked_actor_id resolution hop itself: a
/// CRM-linked <c>AttendanceRecord</c> is found only by resolving the actor's client id first, across the
/// two modules' own DbContexts (docs/ui/pages/platform/users/spec.md → "client-scoped modules go through
/// CRM").
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class AttendanceRecordEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public AttendanceRecordEmptinessProbeTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private AttendanceDbContext Attendance() => new(new DbContextOptionsBuilder<AttendanceDbContext>()
        .UseNpgsql(_db.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance"))
        .Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWithAnAttendanceRecordUnderTheirLinkedClient()
    {
        var actorId = PlatformActorId.New();
        var tenantId = new TenantId(Guid.NewGuid());
        var client = Client.CreateLinked(tenantId, actorId, "person@example.com");

        await using (var crm = Crm())
        {
            crm.Clients.Add(client);
            await crm.SaveChangesAsync();
        }

        await using (var attendance = Attendance())
        {
            var record = AttendanceRecord.Create(tenantId, BookingId.New(), new ClientId(client.Id.Value));
            attendance.AttendanceRecords.Add(record);
            await attendance.SaveChangesAsync();
        }

        await using var crmRead = Crm();
        await using var attendanceRead = Attendance();
        var resolver = new CrmLinkedClientIdsResolver(crmRead);
        var probe = new AttendanceRecordEmptinessProbe(attendanceRead, resolver);

        var answer = await probe.ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsUnknown_ForAnActorWithNoLinkedClient()
    {
        await using var crmRead = Crm();
        await using var attendanceRead = Attendance();
        var resolver = new CrmLinkedClientIdsResolver(crmRead);
        var probe = new AttendanceRecordEmptinessProbe(attendanceRead, resolver);

        var answer = await probe.ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Unknown, answer);
    }
}
