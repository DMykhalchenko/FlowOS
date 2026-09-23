// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Mastery;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class MasteryOccurrenceCreditEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public MasteryOccurrenceCreditEmptinessProbeTests(OutboxFixture db) => _db = db;

    private PractitionerDbContext Db() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWithACreditedOccurrence()
    {
        var actorId = PlatformActorId.New();

        await using (var db = Db())
        {
            db.MasteryOccurrenceCredits.Add(new MasteryOccurrenceCredit(
                actorId, MasteryOccurrenceRef.From(Guid.NewGuid()), "Yoga", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new MasteryOccurrenceCreditEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoCreditedOccurrence()
    {
        await using var read = Db();
        var answer = await new MasteryOccurrenceCreditEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
