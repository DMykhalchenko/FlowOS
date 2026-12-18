// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// D18-H1 (#7360) — the host's «Підтвердити оренду» item, end to end: the real request aggregate writes its events through the outbox interceptor, the real
// drainer delivers them to the real handlers, and the item lands in (and leaves) Postgres. Nothing is told what the payload looks like.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class HallRentalRequestActionItemThroughTheOutboxTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _landlord = new(Guid.NewGuid());
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly Guid _hall = Guid.NewGuid();

    public HallRentalRequestActionItemThroughTheOutboxTests(OutboxFixture db) => _db = db;

    private LeasingDbContext Leasing() => new(new DbContextOptionsBuilder<LeasingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private NotificationsDbContext Notifications() => new(new DbContextOptionsBuilder<NotificationsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>().UseNpgsql(_db.ConnectionString).Options);

    // On the whole hour: a rental request off the half-hour grid is refused (DEC-284 D28-K16), and the clock is not on it.
    private static DateTimeOffset In(TimeSpan span)
    {
        var at = DateTimeOffset.UtcNow + span;
        return new DateTimeOffset(at.Year, at.Month, at.Day, at.Hour, 0, 0, TimeSpan.Zero);
    }

    private async Task<HallRentalRequest> RequestAsync(bool autoConfirmed, TimeSpan startsIn)
    {
        var start = In(startsIn);
        var now = DateTimeOffset.UtcNow.AddMinutes(-1);
        var request = HallRentalRequest.Request(_landlord, _teacher, _hall, start, start.AddMinutes(90), 24, now);
        if (autoConfirmed)
        {
            // Auto confirmation: confirmed in the same unit of work as the asking, so both events leave in one commit.
            var lease = HostLease.GrantForRental(_landlord, _teacher, _hall, start, start.AddMinutes(90), now);
            request.Confirm(30_000, lease.Id, now);
            await using var autoCtx = Leasing();
            autoCtx.HostLeases.Add(lease);
            autoCtx.HallRentalRequests.Add(request);
            await autoCtx.SaveChangesAsync();
            return request;
        }

        await using var ctx = Leasing();
        ctx.HallRentalRequests.Add(request);
        await ctx.SaveChangesAsync();
        return request;
    }

    private async Task ConfirmAsync(HallRentalRequestId id)
    {
        await using var ctx = Leasing();
        var request = await ctx.HallRentalRequests.SingleAsync(r => r.Id == id);
        var lease = HostLease.GrantForRental(_landlord, _teacher, _hall, request.WindowStartUtc, request.WindowEndUtc, DateTimeOffset.UtcNow.AddMinutes(-1));
        ctx.HostLeases.Add(lease);
        request.Confirm(30_000, lease.Id, DateTimeOffset.UtcNow);
        await ctx.SaveChangesAsync();
    }

    private async Task DeclineAsync(HallRentalRequestId id)
    {
        await using var ctx = Leasing();
        var request = await ctx.HallRentalRequests.SingleAsync(r => r.Id == id);
        request.Decline("hall_busy", DateTimeOffset.UtcNow);
        await ctx.SaveChangesAsync();
    }

    private async Task<int> DrainAsync()
    {
        await using var leasing = Leasing();
        await using var notifications = Notifications();
        await using var log = Log();
        var items = new ActionItemRepository(notifications);
        var requests = new HallRentalRequestRepository(leasing);
        var create = new CreateActionItemHandler(items);
        var resolve = new ResolveActionItemsHandler(items);

        IOutboxEventHandler[] handlers =
        [
            new HallRentalRequestedActionItemHandler(create, requests, TimeProvider.System),
            new HallRentalRequestConfirmedActionItemHandler(resolve, TimeProvider.System),
            new HallRentalRequestDeclinedActionItemHandler(resolve, TimeProvider.System),
            new HallRentalRequestCancelledActionItemHandler(resolve, TimeProvider.System),
        ];

        return await new OutboxDrainer(log, handlers, TimeProvider.System, NullLogger<OutboxDrainer>.Instance)
            .DrainAsync(batchSize: 100, CancellationToken.None);
    }

    private async Task<List<ActionItem>> ItemsAsync()
    {
        await using var ctx = Notifications();
        return await ctx.ActionItems.AsNoTracking().Where(i => i.TenantId == _landlord).ToListAsync();
    }

    private async Task ResetHandledStampAsync(string eventTypeSuffix)
    {
        await using var log = Log();
        await log.Messages
            .Where(m => m.TenantId == _landlord && m.EventType.EndsWith(eventTypeSuffix))
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.HandledAtUtc, (DateTimeOffset?)null));
    }

    [Fact]
    public async Task AManualRequest_OpensTheHostsItem_AndConfirmingItClosesIt()
    {
        var request = await RequestAsync(autoConfirmed: false, startsIn: TimeSpan.FromDays(3));

        await DrainAsync();

        var item = Assert.Single(await ItemsAsync());
        Assert.Equal(ActionItemType.HallRentalRequest, item.Type);
        Assert.Equal(ActionItemSubjectKind.HallRentalRequest, item.SubjectKind);
        Assert.Equal(request.Id.Value, item.SubjectId);
        Assert.Equal(ActionItemRecipient.ForSpace(_landlord).ToString(), item.RecipientRef);
        Assert.True((item.DeadlineUtc!.Value - request.WindowStartUtc).Duration() < TimeSpan.FromMilliseconds(1));
        Assert.True(item.IsOpen);

        await ConfirmAsync(request.Id);
        await DrainAsync();

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await ItemsAsync()).Status);
    }

    [Fact]
    public async Task ADeclinedRequest_ClosesItsItem()
    {
        var request = await RequestAsync(autoConfirmed: false, startsIn: TimeSpan.FromDays(3));
        await DrainAsync();

        await DeclineAsync(request.Id);
        await DrainAsync();

        Assert.Equal(ActionItemStatus.Declined, Assert.Single(await ItemsAsync()).Status);
    }

    // The control of the test above: the same asking under Auto confirmation never shows the host anything.
    [Fact]
    public async Task AnAutoConfirmedRequest_OpensNoItem()
    {
        await RequestAsync(autoConfirmed: true, startsIn: TimeSpan.FromDays(3));

        await DrainAsync();

        Assert.Empty(await ItemsAsync());
    }

    [Fact]
    public async Task ASecondDeliveryOfTheRequest_LeavesOneItem()
    {
        await RequestAsync(autoConfirmed: false, startsIn: TimeSpan.FromDays(3));
        await DrainAsync();

        await ResetHandledStampAsync("HallRentalRequested");
        await DrainAsync();

        Assert.Single(await ItemsAsync());
    }
}
