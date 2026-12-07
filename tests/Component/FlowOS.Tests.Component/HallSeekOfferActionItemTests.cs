// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63b (#12320) — «Світлий зал · пропозиція · Переглянути»: the teacher's item for a host's offer, and the ends that close it. Through the real handlers and the real ActionItem
// repository, fed the payload exactly as the outbox stores it (the offer's own events, raised by the aggregate).
public sealed class HallSeekOfferActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FixedTime _time = new(Now);
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly HallSeekRequestId _request = HallSeekRequestId.New();

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private HallSeekOffer Offer() => HallSeekOffer.Offer(
        TenantId.New(), _request, _teacher, Guid.NewGuid(), HallSeekDays.Tuesday, new TimeOnly(19, 0), HallSeekDuration.OneAndHalfHours,
        new DateOnly(2099, 6, 2), new DateOnly(2099, 6, 16), 45_000, Now);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(null, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private async Task<HallSeekOffer> OpenAsync()
    {
        var offer = Offer();
        await SendAsync(new HallSeekOfferMadeActionItemHandler(new CreateActionItemHandler(Items()), _time), offer.DomainEvents.OfType<HallSeekOfferMade>().Single());
        return offer;
    }

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task AnOfferOpensTheTeachersItem_AboutTheOffer_WithNoDeadline()
    {
        var offer = await OpenAsync();

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.HallSeekOffer, item.Type);
        Assert.Equal(ActionItemSubjectKind.HallSeekOffer, item.SubjectKind);
        Assert.Equal(offer.Id.Value, item.SubjectId);
        Assert.Null(item.DeadlineUtc);
        Assert.Null(item.TenantId);
        Assert.Equal(ActionItemStatus.Open, item.Status);
        Assert.Contains(_teacher.Value.ToString(), item.RecipientRef);
    }

    [Fact]
    public async Task ARedeliveredOpeningNeverOpensASecondItem()
    {
        var offer = Offer();
        var made = offer.DomainEvents.OfType<HallSeekOfferMade>().Single();
        var handler = new HallSeekOfferMadeActionItemHandler(new CreateActionItemHandler(Items()), _time);

        await SendAsync(handler, made);
        await SendAsync(handler, made);

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task TheTeachersBooking_ClosesTheItemAsDone_ByThePerson()
    {
        var offer = await OpenAsync();
        offer.Book(Now.AddHours(1));

        await SendAsync(new HallSeekOfferBookedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), offer.DomainEvents.OfType<HallSeekOfferBooked>().Single());

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Done, item.Status);
        Assert.Equal(ActionItemClosedBy.Person, item.ClosedBy);
    }

    [Fact]
    public async Task TheTeachersDecline_PutsTheItemAway_AsOneThePersonClosed()
    {
        var offer = await OpenAsync();
        offer.Decline(Now.AddHours(1));

        await SendAsync(new HallSeekOfferDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), offer.DomainEvents.OfType<HallSeekOfferDeclined>().Single());

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Expired, item.Status);
        Assert.Equal(ActionItemClosedBy.Person, item.ClosedBy);
    }

    [Fact]
    public async Task AnOfferClosedByAnotherBooking_ClosesTheItemAsExpired_NobodyAnswered()
    {
        var offer = await OpenAsync();
        offer.Close(Now.AddHours(1));

        await SendAsync(new HallSeekOfferClosedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), offer.DomainEvents.OfType<HallSeekOfferClosed>().Single());

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Expired, item.Status);
        Assert.Equal(ActionItemClosedBy.Event, item.ClosedBy);
    }

    [Fact]
    public async Task ARequestThatEnds_ClosesEveryLiveOffersItem_AndNoOtherOne()
    {
        var first = await OpenAsync();
        var second = await OpenAsync();
        var elsewhere = Offer();
        await SendAsync(new HallSeekOfferMadeActionItemHandler(new CreateActionItemHandler(Items()), _time), elsewhere.DomainEvents.OfType<HallSeekOfferMade>().Single());
        var offers = Substitute.For<IHallSeekOfferRepository>();
        offers.ListLiveForRequestAsync(_request, Arg.Any<CancellationToken>()).Returns([first, second]);

        await SendAsync(
            new HallSeekRequestWithdrawnOfferItemsHandler(offers, new ResolveActionItemsHandler(Items()), _time),
            new HallSeekRequestWithdrawn(_request, _teacher, Now.AddHours(1)));

        var items = await AllAsync();
        Assert.Equal(3, items.Count);
        Assert.Equal(2, items.Count(i => i.Status == ActionItemStatus.Expired));
        Assert.Equal(ActionItemStatus.Open, items.Single(i => i.SubjectId == elsewhere.Id.Value).Status);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
