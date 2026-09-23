// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PractitionerCalendarBusyBlockEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public PractitionerCalendarBusyBlockEmptinessProbeTests(OutboxFixture db) => _db = db;

    private PractitionerDbContext Db() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWithABusyBlock()
    {
        var actorId = PlatformActorId.New();
        var now = DateTimeOffset.UtcNow;

        await using (var db = Db())
        {
            db.PractitionerCalendarBusyBlocks.Add(PractitionerCalendarBusyBlock.Create(
                actorId, PractitionerIntegrationId.New(), now, now.AddHours(1), now));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new PractitionerCalendarBusyBlockEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoBusyBlock()
    {
        await using var read = Db();
        var answer = await new PractitionerCalendarBusyBlockEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
