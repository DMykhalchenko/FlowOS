// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Seats;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// #14124 — DEC-233 gives the online side of a hybrid class no limit; an individual class is one seat however it is attended.
public sealed class OneSeatClassHandlerTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private readonly FakeBookingRepository _repo = new();
    private readonly SlotId _slot = SlotId.New();
    private readonly FixedClock _clock = new();

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Seats(bool oneSeat) : ISlotSeatRule
    {
        public Task<bool> IsOneSeatAsync(SlotId slotId, CancellationToken cancellationToken) => Task.FromResult(oneSeat);
    }

    private Task BookOnlineAsync() => new CreateBookingForActorOnTenantSlotHandler(_repo, _clock).HandleAsync(
        new CreateBookingForActorOnTenantSlotCommand(PlatformActorId.New(), Tenant, _slot, 1, true, false, Start, true, SlotFormat: ClassFormat.Hybrid, AttendanceMode: AttendanceMode.Online) { Author = BookingAuthor.Person },
        CancellationToken.None);

    private Task SecondPersonAsync(string door, ISlotSeatRule rule) => door switch
    {
        "studio, online" => new CreateBookingHandler(_repo, clock: _clock, seatRule: rule).HandleAsync(Studio(AttendanceMode.Online), CancellationToken.None),
        "studio, hall" => new CreateBookingHandler(_repo, clock: _clock, seatRule: rule).HandleAsync(Studio(AttendanceMode.InPerson), CancellationToken.None),
        "walk-in" => new CreateWalkInBookingHandler(_repo, clock: _clock, seatRule: rule).HandleAsync(
            new CreateWalkInBookingCommand(Tenant, ClientId.New(), _slot, 1, false, false, true, SlotFormat: ClassFormat.Hybrid), CancellationToken.None),
        "teacher's class in a studio hall" => new CreateBookingForActorOnTenantSlotHandler(_repo, _clock, seatRule: rule).HandleAsync(
            new CreateBookingForActorOnTenantSlotCommand(PlatformActorId.New(), Tenant, _slot, 1, true, false, Start, true, SlotFormat: ClassFormat.Hybrid, AttendanceMode: AttendanceMode.Online) { Author = BookingAuthor.Person },
            CancellationToken.None),
        "class with no studio" => new CreateVenuelessBookingHandler(_repo, _clock, seatRule: rule).HandleAsync(
            new CreateVenuelessBookingCommand(PlatformActorId.New(), _slot, 1, false, Start, true, SlotFormat: ClassFormat.Hybrid, AttendanceMode: AttendanceMode.Online) { Author = BookingAuthor.Person },
            CancellationToken.None),
        "invitation" => new InviteStudentToClassHandler(_repo, _clock, rule).HandleAsync(Invite(PlatformActorId.New()), CancellationToken.None),
        _ => throw new ArgumentOutOfRangeException(nameof(door), door, null),
    };

    private CreateBookingCommand Studio(AttendanceMode mode) =>
        new(Tenant, ClientId.New(), _slot, 1, TenantSuspended: false, BookerIsSlotInstructor: false, Start, SlotStatusIsBookingOpen: true, SlotFormat: ClassFormat.Hybrid, AttendanceMode: mode)
        { Author = BookingAuthor.Person };

    private InviteStudentToClassCommand Invite(PlatformActorId student) =>
        new(PlatformActorId.New(), student, null, _slot, 1, true, false, true, Start, Now.AddDays(1), ClassFormat.Hybrid);

    [Theory]
    [InlineData("studio, online")]
    [InlineData("studio, hall")]
    [InlineData("walk-in")]
    [InlineData("teacher's class in a studio hall")]
    [InlineData("class with no studio")]
    [InlineData("invitation")]
    public async Task AnIndividualClassBookedOnlineHasNoSecondSeat(string door)
    {
        await BookOnlineAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SecondPersonAsync(door, new Seats(oneSeat: true)));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Theory]
    [InlineData("studio, online")]
    [InlineData("studio, hall")]
    [InlineData("walk-in")]
    [InlineData("teacher's class in a studio hall")]
    [InlineData("class with no studio")]
    [InlineData("invitation")]
    public async Task AGroupHybridClassKeepsItsHallSeatForTheNextPerson(string door)
    {
        await BookOnlineAsync();

        await SecondPersonAsync(door, new Seats(oneSeat: false));

        Assert.Equal(2, (await _repo.GetBySlotIdsAsync([_slot], CancellationToken.None)).Count);
    }

    [Fact]
    public async Task AnInvitationToAnIndividualClassSomeoneElseBookedOnlineCannotBeAccepted()
    {
        var student = PlatformActorId.New();
        var invitation = await new InviteStudentToClassHandler(_repo, _clock).HandleAsync(Invite(student), CancellationToken.None);
        await BookOnlineAsync();
        var accept = new AcceptBookingInvitationHandler(_repo, _clock, new Seats(oneSeat: true));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => accept.HandleAsync(
            new AcceptBookingInvitationCommand(student, new BookingId(invitation.BookingId), 1, ClassFormat.Hybrid), CancellationToken.None));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMoveIntoAnIndividualClassBookedOnlineIsNeitherProposedNorAccepted(bool bookedBeforeTheProposal)
    {
        var host = PlatformActorId.New();
        var person = PlatformActorId.New();
        var original = await new CreateVenuelessBookingHandler(_repo, _clock).HandleAsync(
            new CreateVenuelessBookingCommand(person, SlotId.New(), 5, false, Start, true) { Author = BookingAuthor.Person }, CancellationToken.None);
        var propose = new ProposeBookingTransferCommand(host, person, new BookingId(original.Id), Start, null, _slot, 1, false, true, Start.AddDays(1), ClassFormat.Hybrid);
        var rule = new Seats(oneSeat: true);

        Func<Task> act;
        if (bookedBeforeTheProposal)
        {
            await BookOnlineAsync();
            act = () => new ProposeBookingTransferHandler(_repo, _clock, rule).HandleAsync(propose, CancellationToken.None);
        }
        else
        {
            var proposal = await new ProposeBookingTransferHandler(_repo, _clock, rule).HandleAsync(propose, CancellationToken.None);
            await BookOnlineAsync();
            act = () => new AcceptBookingTransferHandler(_repo, _clock, rule).HandleAsync(
                new AcceptBookingTransferCommand(person, new BookingId(proposal.BookingId), 1, ClassFormat.Hybrid), CancellationToken.None);
        }

        Assert.Equal("booking.class_is_full", (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message);
    }
}
