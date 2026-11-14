// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure.Zoom;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>Zoom Z1 (#10373) — the per-probe non-zero controls the registry-completeness test names, against the real tables.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ZoomEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;

    public ZoomEmptinessProbeTests(OutboxFixture db) => _db = db;

    private IntegrationsDbContext Db() => new(new DbContextOptionsBuilder<IntegrationsDbContext>().UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ConnectionProbe_ReturnsNonZeroForAPersonWithAConnection_AndZeroForAnotherPerson()
    {
        var actor = PlatformActorId.New();
        await using (var write = Db())
        {
            write.ZoomConnections.Add(ZoomConnection.Create(actor, Now));
            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var probe = new ZoomConnectionEmptinessProbe(read);

        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(actor, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }

    [Fact]
    public async Task RequestProbe_ReturnsNonZeroForAPersonWithARequest_AndZeroForAnotherPerson()
    {
        var actor = PlatformActorId.New();
        await using (var write = Db())
        {
            write.ZoomMeetingRequests.Add(ZoomMeetingRequest.Begin(actor, Guid.NewGuid(), Now));
            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var probe = new ZoomMeetingRequestEmptinessProbe(read);

        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(actor, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }

    [Fact]
    public async Task TheUniqueKey_RefusesASecondRequestForTheSamePersonAndSlot_BeforeAnythingCanReachZoom()
    {
        var actor = PlatformActorId.New();
        var slot = Guid.NewGuid();
        await using (var first = Db())
        {
            first.ZoomMeetingRequests.Add(ZoomMeetingRequest.Begin(actor, slot, Now));
            await first.SaveChangesAsync();
        }

        await using var second = Db();
        second.ZoomMeetingRequests.Add(ZoomMeetingRequest.Begin(actor, slot, Now));

        await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Erasure_LeavesBothProbesAtZero_AndTouchesNobodyElse()
    {
        var gone = PlatformActorId.New();
        var stays = PlatformActorId.New();
        await using (var write = Db())
        {
            write.ZoomConnections.AddRange(ZoomConnection.Create(gone, Now), ZoomConnection.Create(stays, Now));
            write.ZoomMeetingRequests.AddRange(ZoomMeetingRequest.Begin(gone, Guid.NewGuid(), Now), ZoomMeetingRequest.Begin(stays, Guid.NewGuid(), Now));
            await write.SaveChangesAsync();
        }

        await using (var erase = Db())
        {
            await new FlowOS.Modules.Integrations.Application.Zoom.EraseZoomDataHandler(new ZoomConnectionRepository(erase), new ZoomMeetingRequestRepository(erase))
                .HandleAsync(new FlowOS.Modules.Integrations.Application.Zoom.EraseZoomDataCommand(gone), default);
        }

        await using var read = Db();
        Assert.Equal(ProbeAnswer.Zero, await new ZoomConnectionEmptinessProbe(read).ProbeAsync(gone, default));
        Assert.Equal(ProbeAnswer.Zero, await new ZoomMeetingRequestEmptinessProbe(read).ProbeAsync(gone, default));
        Assert.Equal(ProbeAnswer.NonZero, await new ZoomConnectionEmptinessProbe(read).ProbeAsync(stays, default));
        Assert.Equal(ProbeAnswer.NonZero, await new ZoomMeetingRequestEmptinessProbe(read).ProbeAsync(stays, default));
    }
}
