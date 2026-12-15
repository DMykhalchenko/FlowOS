// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-377 / #8350 — the detail's one question: what this person may see of this class. The reader's answer put through EventAccess, in a fresh scope.
public sealed class EventAccessClientTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(3);
    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly TenantId _space = TenantId.New();
    private readonly FakePersonOccurrenceRelationRepository _rows = new();
    private readonly ISpaceAuthority _spaces = Substitute.For<ISpaceAuthority>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IFollowedOccurrences _followed = Substitute.For<IFollowedOccurrences>();
    private readonly IHallRentalRequestRepository _rentals = Substitute.For<IHallRentalRequestRepository>();
    private readonly ScheduleSlot _slot;
    private readonly EventAccessClient _client;

    public EventAccessClientTests()
    {
        _slot = ScheduleSlot.CreateHistoricalFixture(_space, "Yin", new TimeRange(Start, Start.AddHours(1)), 10, "Yin", HallId.New());
        _slot.OpenBooking();
        _slots.FindByIdAsync(_slot.Id, Arg.Any<CancellationToken>()).Returns(_slot);
        _followed.ListAsync(_person, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);

        var services = new ServiceCollection();
        services.AddSingleton(_slots);
        services.AddSingleton(_rentals);
        services.AddScoped(_ => new PersonOccurrenceReader(_rows, _spaces, _slots, _followed));
        _client = new EventAccessClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task AFollowerOfTheClass_FollowsOnly_AndSeesThePublicViewNothingMore()
    {
        _followed.ListAsync(_person, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([new FollowedOccurrence(_slot.Id.Value, Start)]);

        var result = await _client.GetAsync(_person, _slot.Id.Value, CancellationToken.None);

        Assert.True(result.FollowsOnly);
        Assert.True(result.View.Shows(EventField.Availability));
        Assert.False(result.View.Shows(EventField.BookedCount));
        Assert.False(result.View.Shows(EventField.Names));
        Assert.True(result.View.Allows(EventAction.Book | EventAction.Unfollow));
    }

    [Fact]
    public async Task APersonWithNoRelation_GetsNothing()
    {
        var result = await _client.GetAsync(_person, _slot.Id.Value, CancellationToken.None);

        Assert.Equal(EventAccessResult.Nothing, result);
        Assert.False(result.FollowsOnly);
    }

    [Fact]
    public async Task ABookedStudent_IsNotAFollowerOnly_AndGetsTheStudentView()
    {
        _rows.SlotStarts[_slot.Id] = Start;
        await _rows.TryAddAsync(PersonOccurrenceRelation.Begin(_person, _slot.Id, OccurrenceRelationFlags.Booked, Start, DateTimeOffset.UtcNow), default);

        var result = await _client.GetAsync(_person, _slot.Id.Value, CancellationToken.None);

        Assert.False(result.FollowsOnly);
        Assert.Equal(PersonOccurrenceRoles.Attending, result.Roles);
        Assert.True(result.View.Allows(EventAction.CancelOwnBooking));
    }

    // #7673 — the client feeds the leader's switch to EventAccess: a booked student of a confidential class no longer reads the count of who else is in, and still reads their own booking.
    [Fact]
    public async Task ABookedStudentOfAConfidentialClass_SeesNoCount_ButTheirOwnBooking()
    {
        _slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        _rows.SlotStarts[_slot.Id] = Start;
        await _rows.TryAddAsync(PersonOccurrenceRelation.Begin(_person, _slot.Id, OccurrenceRelationFlags.Booked, Start, Start), default);

        var result = await _client.GetAsync(_person, _slot.Id.Value, CancellationToken.None);

        Assert.False(result.View.Shows(EventField.BookedCount));
        Assert.True(result.View.Shows(EventField.OwnBooking));
    }

    [Fact]
    public async Task ABookedStudentOfAnOrdinaryClass_StillSeesTheCount()
    {
        _rows.SlotStarts[_slot.Id] = Start;
        await _rows.TryAddAsync(PersonOccurrenceRelation.Begin(_person, _slot.Id, OccurrenceRelationFlags.Booked, Start, Start), default);

        var result = await _client.GetAsync(_person, _slot.Id.Value, CancellationToken.None);

        Assert.True(result.View.Shows(EventField.BookedCount));
    }

    // #8360 — a class of a renter in the studio's hall is read as rented out through the confirmed rental that holds it: the hall owner gets the count and no names;
    // their own class in the same hall keeps the space view; a cancelled rental covers nothing.
    private static readonly DateTimeOffset RentalAnchor = new(2100, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset RentedStart = RentalAnchor.AddDays(10).AddHours(10);

    private (ScheduleSlot Slot, HallRentalRequest Request) RentersClass(bool cancelled = false, bool windowMissesClass = false)
    {
        var renter = PlatformActorId.New();
        var hall = HallId.New();
        var slot = ScheduleSlot.Create(
            _space, "Віньяса", new TimeRange(RentedStart, RentedStart.AddHours(1)), 12, "yoga", hallId: hall, ownedBy: SlotOwner.Practitioner(renter));
        slot.OpenBooking();
        var windowStart = windowMissesClass ? RentedStart.AddDays(1) : RentedStart;
        var request = HallRentalRequest.Request(_space, renter, hall.Value, windowStart, windowStart.AddHours(1), freeCancelHours: 24, now: RentalAnchor);
        request.Confirm(40000, HostLeaseId.New(), RentalAnchor);
        if (cancelled)
            request.Cancel(RentalParty.Requester, "test", RentalAnchor);

        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        _rentals.ListForLandlordAsync(_space, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<HallRentalRequest>>([request]));
        _spaces.IsOwnerOrAdminAsync(_person, _space, Arg.Any<CancellationToken>()).Returns(true);
        _followed.ListAsync(_person, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);
        return (slot, request);
    }

    [Fact]
    public async Task TheOwnerOfAHallRentedToATeacher_SeesTheRentedHallView_ACountAndNoNames()
    {
        var (slot, _) = RentersClass();

        var result = await _client.GetAsync(_person, slot.Id.Value, CancellationToken.None);

        Assert.True(result.View.Shows(EventField.BookedCount));
        Assert.False(result.View.Shows(EventField.Names));
        Assert.True(result.View.Allows(EventAction.CancelRental));
    }

    [Fact]
    public async Task TheOwnerOfTheSpace_SeesTheSpaceViewOfTheirOwnClassInTheSameHall()
    {
        _spaces.IsOwnerOrAdminAsync(_person, _space, Arg.Any<CancellationToken>()).Returns(true);
        _rentals.ListForLandlordAsync(_space, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<HallRentalRequest>>([]));

        var result = await _client.GetAsync(_person, _slot.Id.Value, CancellationToken.None);

        Assert.True(result.View.Shows(EventField.Names));
        Assert.False(result.View.Allows(EventAction.CancelRental));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ARentalThatIsCancelledOrWhoseWindowMissesTheClass_NoLongerMakesItTheRenters(bool cancelled, bool windowMissesClass)
    {
        var (slot, _) = RentersClass(cancelled, windowMissesClass);

        var result = await _client.GetAsync(_person, slot.Id.Value, CancellationToken.None);

        Assert.True(result.View.Shows(EventField.Names));
        Assert.False(result.View.Allows(EventAction.CancelRental));
    }
}
