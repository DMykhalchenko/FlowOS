// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class TeacherClientProfileEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public TeacherClientProfileEmptinessProbeTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Db() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForTheTeacher()
    {
        var teacher = PlatformActorId.New();

        await using (var db = Db())
        {
            db.TeacherClientProfiles.Add(TeacherClientProfile.ProvisionOnFirstContact(
                teacher, PlatformActorId.New(), "Client", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new TeacherClientProfileEmptinessProbe(read).ProbeAsync(teacher, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsNonZero_ForTheClient()
    {
        var client = PlatformActorId.New();

        await using (var db = Db())
        {
            db.TeacherClientProfiles.Add(TeacherClientProfile.ProvisionOnFirstContact(
                PlatformActorId.New(), client, "Client", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new TeacherClientProfileEmptinessProbe(read).ProbeAsync(client, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnUninvolvedActor()
    {
        await using var read = Db();
        var answer = await new TeacherClientProfileEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
