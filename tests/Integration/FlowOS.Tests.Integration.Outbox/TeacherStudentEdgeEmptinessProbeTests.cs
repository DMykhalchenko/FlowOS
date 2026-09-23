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
public sealed class TeacherStudentEdgeEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public TeacherStudentEdgeEmptinessProbeTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Db() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForTheTeacher()
    {
        var teacher = PlatformActorId.New();

        await using (var db = Db())
        {
            db.TeacherStudentEdges.Add(TeacherStudentEdge.Open(teacher, PlatformActorId.New()));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new TeacherStudentEdgeEmptinessProbe(read).ProbeAsync(teacher, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsNonZero_ForTheStudent()
    {
        var student = PlatformActorId.New();

        await using (var db = Db())
        {
            db.TeacherStudentEdges.Add(TeacherStudentEdge.Open(PlatformActorId.New(), student));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new TeacherStudentEdgeEmptinessProbe(read).ProbeAsync(student, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnUninvolvedActor()
    {
        await using var read = Db();
        var answer = await new TeacherStudentEdgeEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
