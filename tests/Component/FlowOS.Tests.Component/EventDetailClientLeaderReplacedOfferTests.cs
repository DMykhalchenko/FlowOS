// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingEntity = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// Layer 3/4 of #11308 (the hotspot «EventDetailClient.GetLeaderReplacedOfferAsync», 0 % of it ran): a student who booked BEFORE the leader of a class was replaced, and
// whose class has not started, is offered the choice to cancel (D21-S6); anybody else — a class that was not replaced, one that has started, a booking made after the
// replacement or no longer confirmed, a leader with no name — is offered nothing.
public sealed class EventDetailClientLeaderReplacedOfferTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private DateTimeOffset _now = Anchor.AddDays(3);

    private sealed class Clock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }

    private EventDetailClient Client()
    {
        var provider = new ServiceCollection()
            .AddSingleton(_slots).AddSingleton(_bookings).AddSingleton(_instructors)
            .AddSingleton<TimeProvider>(new Clock(() => _now))
            .AddSingleton(new GetEventDetailHandler(_slots, _instructors, Substitute.For<IHallRepository>()))
            .BuildServiceProvider();
        return new EventDetailClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private StudioInstructor Instructor(string name) => StudioInstructor.Create(_tenant, name);

    private void RosterSays(params StudioInstructor[] roster) =>
        _instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<StudioInstructor>>([.. roster.Where(r => ((IReadOnlyList<StudioInstructorId>)call[0]).Contains(r.Id))]));

    // A class led by `original`, replaced by `replacement` at `replacedAt`. Null `replacement` leaves it as it was.
    private ScheduleSlot Slot(StudioInstructor original, StudioInstructor? replacement, DateTimeOffset replacedAt, TenantId? tenant = null)
    {
        var slot = ScheduleSlot.Create(tenant ?? _tenant, "Практика", new TimeRange(ClassStart, ClassStart.AddMinutes(90)), 10, "yoga", HallId.New(), original.Id);
        slot.OpenBooking();
        if (replacement is not null)
            slot.ReplaceLeader(replacement.Id, replacedAt);
        _slots.FindAsync(slot.Id, _tenant, Arg.Any<CancellationToken>()).Returns(slot);
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        return slot;
    }

    private BookingEntity Booking(ScheduleSlot slot, DateTimeOffset requestedAt, bool cancelled = false, bool requested = false)
    {
        var booking = BookingEntity.Create(_tenant, new BookingClientId(Guid.NewGuid()), new BookingSlotId(slot.Id.Value), false, false, true, ClassStart, requestedAt);
        if (!requested)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, requestedAt.AddMinutes(1));
        if (cancelled)
            booking.CancelBecauseClassCancelled(requestedAt.AddHours(1));
        _bookings.FindAsync(booking.Id, _tenant, Arg.Any<CancellationToken>()).Returns(booking);
        return booking;
    }

    [Fact]
    public async Task ABookingMadeBeforeTheReplacement_OfAClassNotYetStarted_IsOfferedTheChoice_NamingBothLeaders()
    {
        var maria = Instructor("Марія Бондар");
        var olena = Instructor("Олена Коваль");
        RosterSays(maria, olena);
        var slot = Slot(maria, olena, Anchor.AddDays(2));
        var booking = Booking(slot, Anchor.AddDays(1));

        var offer = await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, booking.Id.Value, CancellationToken.None);

        Assert.Equal(new LeaderReplacedOffer("Олена Коваль", "Марія Бондар"), offer);
    }

    [Fact]
    public async Task WhenTheOriginalLeaderIsNotOnTheRosterAnyMore_OnlyTheNewLeaderIsNamed()
    {
        var maria = Instructor("Марія Бондар");
        var olena = Instructor("Олена Коваль");
        RosterSays(olena);
        var slot = Slot(maria, olena, Anchor.AddDays(2));
        var booking = Booking(slot, Anchor.AddDays(1));

        var offer = await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, booking.Id.Value, CancellationToken.None);

        Assert.Equal(new LeaderReplacedOffer("Олена Коваль", null), offer);
    }

    [Fact]
    public async Task AClassWhoseLeaderWasNeverReplaced_OffersNothing()
    {
        var maria = Instructor("Марія Бондар");
        RosterSays(maria);
        var slot = Slot(maria, null, Anchor);
        var booking = Booking(slot, Anchor.AddDays(1));

        Assert.Null(await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, booking.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task AClassThatHasStarted_OffersNothing()
    {
        var maria = Instructor("Марія Бондар");
        var olena = Instructor("Олена Коваль");
        RosterSays(maria, olena);
        var slot = Slot(maria, olena, Anchor.AddDays(2));
        var booking = Booking(slot, Anchor.AddDays(1));
        _now = ClassStart;

        Assert.Null(await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, booking.Id.Value, CancellationToken.None));
    }

    // A booking made AFTER the replacement chose the class knowing who leads it: nothing to offer to reconsider.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ABookingMadeAtOrAfterTheReplacement_OffersNothing(int hoursAfter)
    {
        var maria = Instructor("Марія Бондар");
        var olena = Instructor("Олена Коваль");
        RosterSays(maria, olena);
        var replacedAt = Anchor.AddDays(2);
        var slot = Slot(maria, olena, replacedAt);
        var booking = Booking(slot, replacedAt.AddHours(hoursAfter));

        Assert.Null(await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, booking.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task ABookingThatIsNoLongerConfirmed_OffersNothing()
    {
        var maria = Instructor("Марія Бондар");
        var olena = Instructor("Олена Коваль");
        RosterSays(maria, olena);
        var slot = Slot(maria, olena, Anchor.AddDays(2));
        var booking = Booking(slot, Anchor.AddDays(1), cancelled: true);

        Assert.Null(await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, booking.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task ABookingStillOnlyRequested_OffersNothing()
    {
        var maria = Instructor("Марія Бондар");
        var olena = Instructor("Олена Коваль");
        RosterSays(maria, olena);
        var slot = Slot(maria, olena, Anchor.AddDays(2));
        var booking = Booking(slot, Anchor.AddDays(1), requested: true);

        Assert.Null(await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, booking.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task ANewLeaderWithNoName_OffersNothing()
    {
        var maria = Instructor("Марія Бондар");
        var olena = Instructor("Олена Коваль");
        RosterSays(maria);
        var slot = Slot(maria, olena, Anchor.AddDays(2));
        var booking = Booking(slot, Anchor.AddDays(1));

        Assert.Null(await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, booking.Id.Value, CancellationToken.None));
    }

    [Fact]
    public async Task ABookingThatDoesNotExist_OffersNothing()
    {
        var maria = Instructor("Марія Бондар");
        var olena = Instructor("Олена Коваль");
        RosterSays(maria, olena);
        var slot = Slot(maria, olena, Anchor.AddDays(2));

        Assert.Null(await Client().GetLeaderReplacedOfferAsync(slot.Id.Value, Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task AClassThatIsNotThere_OffersNothing()
    {
        Assert.Null(await Client().GetLeaderReplacedOfferAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));
    }
}
