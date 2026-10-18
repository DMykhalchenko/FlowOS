// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6064 — the per-probe non-zero control the spec's registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class HostLeaseEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public HostLeaseEmptinessProbeTests(OutboxFixture db) => _db = db;

    private LeasingDbContext Db() => new(new DbContextOptionsBuilder<LeasingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorGrantedALease()
    {
        var actorId = PlatformActorId.New();
        var now = DateTimeOffset.UtcNow;
        var lease = HostLease.Propose(
            new TenantId(Guid.NewGuid()), actorId, hallId: null,
            now, now.AddDays(30), rateKopecks: 0, now);

        await using (var db = Db())
        {
            db.HostLeases.Add(lease);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new HostLeaseEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoLease()
    {
        await using var read = Db();
        var answer = await new HostLeaseEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }

    // #7337 — the same control for a rental request: any status counts, the requester is the actor.
    [Fact]
    public async Task HallRentalRequestProbe_ReturnsNonZero_ForARequester_AndZeroForAnotherActor()
    {
        var requester = PlatformActorId.New();
        var now = DateTimeOffset.UtcNow;
        var day = now.AddDays(2);
        var start = new DateTimeOffset(day.Year, day.Month, day.Day, day.Hour, 0, 0, TimeSpan.Zero);
        var request = FlowOS.Modules.Leasing.Domain.Rentals.HallRentalRequest.Request(
            new TenantId(Guid.NewGuid()), requester, Guid.NewGuid(), start, start.AddHours(1), 24, now);
        request.Cancel(FlowOS.Modules.Leasing.Domain.Rentals.RentalParty.Requester, "changed_mind", now);

        await using (var db = Db())
        {
            db.HallRentalRequests.Add(request);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var probe = new HallRentalRequestEmptinessProbe(read);

        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(requester, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }
}
