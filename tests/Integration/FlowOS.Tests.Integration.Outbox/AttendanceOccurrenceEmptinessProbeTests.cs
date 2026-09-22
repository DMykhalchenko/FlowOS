// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Attendance.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>
/// #5879 second slice — the per-probe non-zero control the spec's registry-completeness test names
/// (point 2 under *The emptiness indicator*): proves the probe CAN answer "has data", which a run on one
/// operator's own account cannot. Against a real database because the owned-collection subject columns
/// (<c>occurrence_parts.subject</c> etc.) are value-converted, and a fake repository cannot fail the way
/// a mistranslated predicate would.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class AttendanceOccurrenceEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;

    public AttendanceOccurrenceEmptinessProbeTests(OutboxFixture db) => _db = db;

    private AttendanceDbContext Db() => new(new DbContextOptionsBuilder<AttendanceDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorHoldingAParticipantPart()
    {
        var tenantId = new TenantId(Guid.NewGuid());
        var hostActor = PlatformActorId.New();
        var host = TrustSubjectRef.From(hostActor);
        var occurrence = ActOccurrence.Open(tenantId, new SlotId(Guid.NewGuid()), host, Now.AddHours(1));

        await using (var db = Db())
        {
            db.ActOccurrences.Add(occurrence);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new AttendanceOccurrenceEmptinessProbe(read).ProbeAsync(hostActor, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoOccurrenceRow()
    {
        await using var read = Db();
        var answer = await new AttendanceOccurrenceEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
