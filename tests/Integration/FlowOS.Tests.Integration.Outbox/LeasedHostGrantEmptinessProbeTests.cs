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
public sealed class LeasedHostGrantEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public LeasedHostGrantEmptinessProbeTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForTheGrantee()
    {
        var grantee = PlatformActorId.New();
        var now = DateTimeOffset.UtcNow;

        await using (var db = Db())
        {
            db.LeasedHostGrants.Add(LeasedHostGrant.Project(
                Guid.NewGuid(), TenantId.New(), grantee, hallId: null, rateKopecks: 1000,
                effectiveFromUtc: now, effectiveToUtc: now.AddDays(30), projectedAtUtc: now));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new LeasedHostGrantEmptinessProbe(read).ProbeAsync(grantee, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoGrant()
    {
        await using var read = Db();
        var answer = await new LeasedHostGrantEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}
