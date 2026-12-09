// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63x (4) (#12375, board ActualHallSeekMatch) — «Камерний зал · Переглянути»: the teacher's item for a hall that fits a request, and the ends that close it. Through the real handlers and the real
// ActionItem repository, fed the payload exactly as the outbox stores it (the notice's own event, raised by the aggregate).
public sealed class HallSeekMatchActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FixedTime _time = new(Now);
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly HallSeekRequest _request;
    private readonly HallSeekNotice _notice;

    public HallSeekMatchActionItemTests()
    {
        _request = HallSeekRequest.Publish(
            _teacher, new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null), new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, null, 8, [], null, Now.AddDays(-1));
        _notice = HallSeekNotice.Tell(_request, Guid.NewGuid(), HallSeekNoticeTrigger.HallOpened, Now);
    }

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(null, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private HallSeekHallAvailable Available() => _notice.DomainEvents.OfType<HallSeekHallAvailable>().Single();

    private Task OpenAsync() => SendAsync(new HallSeekHallAvailableActionItemHandler(new CreateActionItemHandler(Items()), _time), Available());

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    private IHallSeekNoticeRepository Notices()
    {
        var notices = Substitute.For<IHallSeekNoticeRepository>();
        notices.ListForRequestAsync(_request.Id, Arg.Any<CancellationToken>()).Returns([_notice]);
        return notices;
    }

    [Fact]
    public async Task AFittingHallOpensTheTeachersItem_AboutTheNotice_WithNoDeadline()
    {
        await OpenAsync();

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.HallSeekMatch, item.Type);
        Assert.Equal(ActionItemSubjectKind.HallSeekNotice, item.SubjectKind);
        Assert.Equal(_notice.Id.Value, item.SubjectId);
        Assert.Null(item.DeadlineUtc);
        Assert.Null(item.TenantId);
        Assert.Equal(ActionItemStatus.Open, item.Status);
        Assert.Contains(_teacher.Value.ToString(), item.RecipientRef);
    }

    [Fact]
    public async Task ARedeliveredNoticeNeverOpensASecondItem()
    {
        await OpenAsync();
        await OpenAsync();

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task AWithdrawnRequest_PutsTheItemAway_AsOneThePersonClosed()
    {
        await OpenAsync();

        await SendAsync(
            new HallSeekRequestWithdrawnMatchItemHandler(Notices(), new ResolveActionItemsHandler(Items()), _time),
            new HallSeekRequestWithdrawn(_request.Id, _teacher, Now.AddHours(1)));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Expired, item.Status);
        Assert.Equal(ActionItemClosedBy.Person, item.ClosedBy);
    }

    [Fact]
    public async Task AnExpiredRequest_ClosesTheItemAsExpired_NobodyAnswered()
    {
        await OpenAsync();

        await SendAsync(
            new HallSeekRequestExpiredMatchItemHandler(Notices(), new ResolveActionItemsHandler(Items()), _time),
            new HallSeekRequestExpired(_request.Id, _teacher, Now.AddDays(30)));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Expired, item.Status);
        Assert.Equal(ActionItemClosedBy.Event, item.ClosedBy);
    }

    [Fact]
    public async Task ABookingThroughAnOffer_ClosesTheItemAsDone_ByThePerson()
    {
        await OpenAsync();

        await SendAsync(
            new HallSeekRequestBookedMatchItemHandler(Notices(), new ResolveActionItemsHandler(Items()), _time),
            new HallSeekRequestBooked(_request.Id, _teacher, Now.AddHours(1)));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Done, item.Status);
        Assert.Equal(ActionItemClosedBy.Person, item.ClosedBy);
    }

    [Fact]
    public async Task ARequestThatEnds_ClosesOnlyTheItemOfItsOwnNotice()
    {
        await OpenAsync();
        var other = HallSeekNotice.Tell(
            HallSeekRequest.Publish(
                _teacher, new HallSeekWhen(HallSeekDays.Friday, HallSeekPartsOfDay.Day, null), new HallSeekPlace("lviv", null),
                HallSeekDuration.OneAndHalfHours, HallSeekArrangement.Regular, null, 8, [], null, Now.AddDays(-1)),
            Guid.NewGuid(), HallSeekNoticeTrigger.HallOpened, Now);
        await SendAsync(new HallSeekHallAvailableActionItemHandler(new CreateActionItemHandler(Items()), _time), other.DomainEvents.OfType<HallSeekHallAvailable>().Single());

        await SendAsync(
            new HallSeekRequestWithdrawnMatchItemHandler(Notices(), new ResolveActionItemsHandler(Items()), _time),
            new HallSeekRequestWithdrawn(_request.Id, _teacher, Now.AddHours(1)));

        var items = await AllAsync();
        Assert.Equal(2, items.Count);
        Assert.Equal(ActionItemStatus.Expired, items.Single(i => i.SubjectId == _notice.Id.Value).Status);
        Assert.Equal(ActionItemStatus.Open, items.Single(i => i.SubjectId == other.Id.Value).Status);
    }

    [Fact]
    public void TheRowOfAMatchedHall_IsASheetlessKind_ThatLeadsToTheHallSearch()
    {
        var item = new ActionItemDto(
            Guid.NewGuid(), ActionItemType.HallSeekMatch, ActionItemSubjectKind.HallSeekNotice, _notice.Id.Value, null, Now, null, ActionItemStatus.Open, null, false, null);

        Assert.Equal(ActionItemSheetKind.HallSeekMatch, ActionItemSheets.KindOf(new ActionItemRow(item, null, null)));
        Assert.Equal($"/practitioner/find-hall?seek={_notice.Id.Value}", ActionItemSheets.HallSeekMatchHref(_notice.Id.Value));
        Assert.Equal("MyNotifications.Action.DoneHallSeekMatch", ActionItemPresentation.DoneKey(item with { Status = ActionItemStatus.Done }));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
