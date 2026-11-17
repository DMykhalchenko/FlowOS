// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingEntity = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// #7921 / DEC-362 — a walk-in booking the host left without a presence mark is asked about ten minutes after it was made: «Відмітити» or «Скасувати», one item per booking.
public sealed class WalkInUnmarkedItemSweeperTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly List<BookingEntity> _bookings = [];
    private readonly List<ActionItem> _items = [];
    private readonly Dictionary<Guid, ActOccurrence> _occurrences = [];
    private readonly List<ScheduleSlot> _slots = [];
    private bool _flagOn = true;

    private (BookingEntity Booking, ScheduleSlot Slot, ActOccurrence Occurrence) WalkIn(TimeSpan confirmedAgo, bool mark = false)
    {
        var slot = ScheduleSlot.Create(_space, "Yoga", new TimeRange(Now - TimeSpan.FromMinutes(30), Now + TimeSpan.FromMinutes(30)), 8, "Hatha", null);
        slot.OpenBooking();
        _slots.Add(slot);

        var client = Guid.NewGuid();
        var booking = BookingEntity.CreateForWalkIn(_space, new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(client), new BookingSlotId(slot.Id.Value), false, false, true, Now - confirmedAgo);
        booking.Confirm(8, false, Now - confirmedAgo);
        _bookings.Add(booking);

        var occurrence = ActOccurrence.Open(_space, new FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId(slot.Id.Value), TrustSubjectRef.From(PlatformActorId.New()), slot.ScheduledRange.EndUtc, "Hatha");
        _occurrences[slot.Id.Value] = occurrence;
        if (mark)
            occurrence.RecordStudentPresent(
                TrustSubjectRef.From(_space, new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(client)), TrustSubjectRef.From(PlatformActorId.New()), CommitKind.WalkIn);

        return (booking, slot, occurrence);
    }

    private WalkInUnmarkedItemSweeper Sweeper()
    {
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.AttendanceWalkInUnmarkedItem).Returns(_flagOn);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetConfirmedWalkInsConfirmedBetweenAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<BookingEntity>>([.. _bookings.Where(b =>
                b.Status == BookingStatus.Confirmed && b.ConfirmedAtUtc >= call.ArgAt<DateTimeOffset>(0) && b.ConfirmedAtUtc <= call.ArgAt<DateTimeOffset>(1))]));
        bookings.GetByIdsAsync(Arg.Any<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<BookingEntity>>([.. _bookings.Where(b => call.ArgAt<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>>(0).Contains(b.Id))]));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>())
            .Returns(call => _slots.FirstOrDefault(s => s.Id == call.ArgAt<ScheduleSlotId>(0)));

        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindBySlotAsync(Arg.Any<FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
            .Returns(call => _occurrences.GetValueOrDefault(call.ArgAt<FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId>(0).Value));
        occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
            .Returns(call => _occurrences.Values.FirstOrDefault(o => o.Id == call.ArgAt<ActOccurrenceId>(0)));

        var items = Substitute.For<IActionItemRepository>();
        items.TryAddAsync(Arg.Any<ActionItem>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var item = call.Arg<ActionItem>();
            if (_items.Any(i => i.Type == item.Type && i.SubjectId == item.SubjectId))
                return Task.FromResult(false);

            _items.Add(item);
            return Task.FromResult(true);
        });
        items.GetOpenSubjectIdsAsync(Arg.Any<ActionItemType>(), Arg.Any<ActionItemSubjectKind>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<Guid>>([.. _items.Where(i => i.Status == ActionItemStatus.Open).Select(i => i.SubjectId)]));
        items.GetOpenBySubjectAsync(Arg.Any<ActionItemType>(), Arg.Any<ActionItemSubjectKind>(), Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<ActionItem>>([.. _items.Where(i => i.Status == ActionItemStatus.Open && i.SubjectId == call.ArgAt<Guid>(2))]));

        return new WalkInUnmarkedItemSweeper(
            bookings, slots, new FindOccurrenceBySlotQueryHandler(occurrences), new GetActOccurrenceQueryHandler(occurrences), Substitute.For<IClientRepository>(),
            new CreateActionItemHandler(items), new ResolveActionItemsHandler(items), items, flags, NullLogger<WalkInUnmarkedItemSweeper>.Instance);
    }

    [Fact]
    public async Task AWalkInLeftUnmarkedForTenMinutes_OpensOneItemForTheSpace()
    {
        var (booking, slot, _) = WalkIn(TimeSpan.FromMinutes(11));

        Assert.Equal(1, await Sweeper().SweepAsync(Now, CancellationToken.None));

        var item = Assert.Single(_items);
        Assert.Equal(ActionItemType.WalkInUnmarked, item.Type);
        Assert.Equal(ActionItemSubjectKind.Booking, item.SubjectKind);
        Assert.Equal(booking.Id.Value, item.SubjectId);
        Assert.Equal(_space, item.TenantId);
        Assert.Equal(slot.ScheduledRange.EndUtc, item.DeadlineUtc);
    }

    [Fact]
    public async Task AWalkInYoungerThanTenMinutes_IsNotAskedAboutYet()
    {
        WalkIn(TimeSpan.FromMinutes(9));

        Assert.Equal(0, await Sweeper().SweepAsync(Now, CancellationToken.None));
        Assert.Empty(_items);
    }

    [Fact]
    public async Task AMarkedWalkIn_OpensNothing()
    {
        WalkIn(TimeSpan.FromMinutes(15), mark: true);

        Assert.Equal(0, await Sweeper().SweepAsync(Now, CancellationToken.None));
        Assert.Empty(_items);
    }

    [Fact]
    public async Task SweepingAgain_DoesNotOpenASecondItemForTheSameBooking()
    {
        WalkIn(TimeSpan.FromMinutes(15));
        var sweeper = Sweeper();

        await sweeper.SweepAsync(Now, CancellationToken.None);
        Assert.Equal(0, await sweeper.SweepAsync(Now.AddMinutes(1), CancellationToken.None));

        Assert.Single(_items);
    }

    [Fact]
    public async Task WhenTheHostMarksThePerson_TheOpenItemCloses()
    {
        var (_, _, occurrence) = WalkIn(TimeSpan.FromMinutes(15));
        var sweeper = Sweeper();
        await sweeper.SweepAsync(Now, CancellationToken.None);
        var client = _bookings.Single().Subject.Id;

        occurrence.RecordStudentPresent(
            TrustSubjectRef.From(_space, new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(client)), TrustSubjectRef.From(PlatformActorId.New()), CommitKind.WalkIn);
        await sweeper.SweepAsync(Now.AddMinutes(1), CancellationToken.None);

        Assert.NotEqual(ActionItemStatus.Open, Assert.Single(_items).Status);
    }

    [Fact]
    public async Task WhenTheHostCancelsTheBooking_TheOpenItemCloses()
    {
        var (booking, _, _) = WalkIn(TimeSpan.FromMinutes(15));
        var sweeper = Sweeper();
        await sweeper.SweepAsync(Now, CancellationToken.None);

        booking.CancelBecauseClassCancelled(Now);
        await sweeper.SweepAsync(Now.AddMinutes(1), CancellationToken.None);

        Assert.NotEqual(ActionItemStatus.Open, Assert.Single(_items).Status);
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsOpened()
    {
        _flagOn = false;
        WalkIn(TimeSpan.FromMinutes(15));

        Assert.Equal(0, await Sweeper().SweepAsync(Now, CancellationToken.None));
        Assert.Empty(_items);
    }
}
