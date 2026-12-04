using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6232 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class SessionInterestRequestEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public SessionInterestRequestEmptinessProbeTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Db() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private async Task SeedAsync(PlatformActorId student, PlatformActorId practitioner)
    {
        var now = DateTimeOffset.UtcNow;
        await using var db = Db();
        db.SessionInterestRequests.Add(SessionInterestRequest.Request(
            student, practitioner, new RequestedWindow(now.AddDays(2)), new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, null, null, now));
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ReturnsNonZero_ForTheStudent()
    {
        var student = PlatformActorId.New();
        await SeedAsync(student, PlatformActorId.New());

        await using var read = Db();
        Assert.Equal(ProbeAnswer.NonZero, await new SessionInterestRequestEmptinessProbe(read).ProbeAsync(student, default));
    }

    [Fact]
    public async Task ReturnsNonZero_ForThePractitioner()
    {
        var practitioner = PlatformActorId.New();
        await SeedAsync(PlatformActorId.New(), practitioner);

        await using var read = Db();
        Assert.Equal(ProbeAnswer.NonZero, await new SessionInterestRequestEmptinessProbe(read).ProbeAsync(practitioner, default));
    }

    [Fact]
    public async Task ReturnsZero_ForAnUninvolvedActor()
    {
        await SeedAsync(PlatformActorId.New(), PlatformActorId.New());

        await using var read = Db();
        Assert.Equal(ProbeAnswer.Zero, await new SessionInterestRequestEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default));
    }
}
