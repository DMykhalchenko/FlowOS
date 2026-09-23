// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class StudioInstructorEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public StudioInstructorEmptinessProbeTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForALinkedInstructor()
    {
        var actorId = PlatformActorId.New();
        var instructor = StudioInstructor.Create(TenantId.New(), "Instructor");
        instructor.LinkActor(actorId);

        await using (var db = Db())
        {
            db.StudioInstructors.Add(instructor);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new StudioInstructorEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnUnlinkedRosterRow()
    {
        // DEC-032 — LinkedActorId is null until the practitioner accepts a StudioCollaboration; an
        // unlinked row is nobody's account data yet.
        await using (var db = Db())
        {
            db.StudioInstructors.Add(StudioInstructor.Create(TenantId.New(), "Instructor"));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new StudioInstructorEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
