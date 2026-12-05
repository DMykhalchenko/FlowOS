// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Relationships;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63q (#12147, layer 15) — the rows of a match in «Потребує дії», and what a booking on a told class closes.
public sealed class SeekMatchActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(3);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FixedTime _time = new(Now);
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly Guid _slot = Guid.NewGuid();
    private readonly Guid _offer = Guid.NewGuid();

    private readonly SessionInterestRequest _request;
    private readonly SeekMatchNotice _notice;

    public SeekMatchActionItemTests()
    {
        _request = SessionInterestRequest.Seek(
            _student, null, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, null, Now);
        _notice = SeekMatchNotice.Tell(_student, [new SeekNoticeItem(_request.Id, _offer, _slot)], Now);
    }

    public void Dispose() => _notifications.Dispose();

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    private async Task OpenRowsAsync(DateTimeOffset start)
    {
        var starts = Substitute.For<IScheduleSlotStartLookup>();
        starts.GetStartsAsync(default!, default).ReturnsForAnyArgs(new Dictionary<ScheduleSlotId, DateTimeOffset> { [new ScheduleSlotId(_slot)] = start });
        var handler = new SeekMatchActionItemHandler(new CreateActionItemHandler(new ActionItemRepository(_notifications)), starts, _time);
        var found = _notice.DomainEvents.OfType<SeekMatchFound>().Single();

        await handler.HandleAsync(OutboxMessage.For(TenantId.Platform, typeof(SeekMatchFound).FullName!, JsonSerializer.Serialize(found), Now), CancellationToken.None);
    }

    // A booking, as the person's own actor, of the date `booked` that belongs to the offer `offer`.
    private async Task BookAsync(Guid booked, Guid offer, ISessionInterestRequestRepository requests)
    {
        var notices = Substitute.For<ISeekMatchNoticeRepository>();
        notices.GetOfStudentAsync(_student, default).ReturnsForAnyArgs([_notice]);
        var offers = Substitute.For<ISlotOfferReader>();
        offers.GetAsync(default!, default).ReturnsForAnyArgs([new SlotOffer(booked, offer, Now)]);
        var handler = new SeekMatchBookedHandler(
            notices, requests, offers, Substitute.For<IClientRepository>(), new ResolveActionItemsHandler(new ActionItemRepository(_notifications)), _time);
        var created = new BookingCreated(null, BookingId.New(), BookingSubject.OfActor(_student), new SlotId(booked), Now);

        await handler.HandleAsync(OutboxMessage.For(TenantId.Platform, typeof(BookingCreated).FullName!, JsonSerializer.Serialize(created), Now), CancellationToken.None);
    }

    private ISessionInterestRequestRepository Requests()
    {
        var requests = Substitute.For<ISessionInterestRequestRepository>();
        requests.FindAsync(_request.Id, default).ReturnsForAnyArgs(_request);
        return requests;
    }

    [Fact]
    public async Task AMatch_OpensTheStudentsRow_UntilTheClassStarts()
    {
        await OpenRowsAsync(Start);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.SeekMatch, item.Type);
        Assert.Equal(ActionItemSubjectKind.Slot, item.SubjectKind);
        Assert.Equal(_slot, item.SubjectId);
        Assert.Null(item.TenantId);
        Assert.Equal(Start, item.DeadlineUtc);
        Assert.Contains(_student.Value.ToString(), item.RecipientRef);
        Assert.Equal("Actual.Actions.Verb.Book", ActionItemPresentation.VerbKey(
            new ActionItemDto(item.Id.Value, item.Type, item.SubjectKind, item.SubjectId, null, Now, Start, ActionItemStatus.Open, null, false, null)));
    }

    [Fact]
    public async Task AClassThatAlreadyStarted_OpensNothing()
    {
        await OpenRowsAsync(Now.AddMinutes(-1));

        Assert.Empty(await AllAsync());
    }

    // Another date of the same series is the same class to the person.
    [Fact]
    public async Task ABookingOfTheSameSeries_ClosesTheRequestAndTheRow()
    {
        await OpenRowsAsync(Start);
        var other = Guid.NewGuid();

        await BookAsync(other, _offer, Requests());

        Assert.Equal(RequestStatus.ClassBooked, _request.Status);
        Assert.Equal(other, _request.LinkedSessionId);
        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ABookingOfAnotherClass_LeavesBothOpen()
    {
        await OpenRowsAsync(Start);

        await BookAsync(Guid.NewGuid(), Guid.NewGuid(), Requests());

        Assert.Equal(RequestStatus.Open, _request.Status);
        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
