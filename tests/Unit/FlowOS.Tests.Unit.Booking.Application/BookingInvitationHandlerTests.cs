using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// DEC-394 (#9279) — the teacher's invitation of a student: its seat, its answers and its lapse.
public sealed class BookingInvitationHandlerTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 19, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly DateTimeOffset T0 = new(2030, 1, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Deadline = new(2030, 1, 6, 19, 0, 0, TimeSpan.Zero);

    private static InviteStudentToClassCommand Invite(PlatformActorId teacher, PlatformActorId student, SlotId slot, int capacity = 2, bool ownClass = true) =>
        new(teacher, student, TenantOfPlace: null, slot, capacity, ownClass, StudentIsSlotInstructor: false, SlotStatusIsBookingOpen: true, Start, Deadline);

    [Fact]
    public async Task AnInvitationHoldsASeat_SoTheLastSeatCannotBeInvitedTwice()
    {
        var repo = new FakeBookingRepository();
        var clock = new Clock(T0);
        var teacher = PlatformActorId.New();
        var slot = SlotId.New();
        var handler = new InviteStudentToClassHandler(repo, clock);

        await handler.HandleAsync(Invite(teacher, PlatformActorId.New(), slot, capacity: 2), CancellationToken.None);
        await handler.HandleAsync(Invite(teacher, PlatformActorId.New(), slot, capacity: 2), CancellationToken.None);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Invite(teacher, PlatformActorId.New(), slot, capacity: 2), CancellationToken.None));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Fact]
    public async Task ASelfServiceBookingOfTheSameClassSeesTheHeldSeatAsTaken()
    {
        var repo = new FakeBookingRepository();
        var clock = new Clock(T0);
        var teacher = PlatformActorId.New();
        var slot = SlotId.New();
        await new InviteStudentToClassHandler(repo, clock).HandleAsync(Invite(teacher, PlatformActorId.New(), slot, capacity: 1), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateVenuelessBookingHandler(repo, clock).HandleAsync(
            new CreateVenuelessBookingCommand(PlatformActorId.New(), slot, SlotCapacity: 1, BookerIsSlotInstructor: false, Start, SlotStatusIsBookingOpen: true), CancellationToken.None));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Fact]
    public async Task ThePersonAlreadyBookedOrInvitedIsADuplicate()
    {
        var repo = new FakeBookingRepository();
        var clock = new Clock(T0);
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var slot = SlotId.New();
        var handler = new InviteStudentToClassHandler(repo, clock);
        await handler.HandleAsync(Invite(teacher, student, slot), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Invite(teacher, student, slot), CancellationToken.None));

        Assert.Equal("booking.duplicate_active_booking", ex.Message);
    }

    [Fact]
    public async Task AClassThatIsNotTheTeachersOwnIsRefused()
    {
        var repo = new FakeBookingRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new InviteStudentToClassHandler(repo, new Clock(T0))
            .HandleAsync(Invite(PlatformActorId.New(), PlatformActorId.New(), SlotId.New(), ownClass: false), CancellationToken.None));

        Assert.Equal("booking.invitation_requires_own_class", ex.Message);
    }

    [Fact]
    public async Task OnlyTheInvitedPersonCanAccept_AndAcceptingConfirmsTheBookingIntoTheLastSeat()
    {
        var repo = new FakeBookingRepository();
        var clock = new Clock(T0);
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var slot = SlotId.New();
        var dto = await new InviteStudentToClassHandler(repo, clock).HandleAsync(Invite(teacher, student, slot, capacity: 1), CancellationToken.None);
        var accept = new AcceptBookingInvitationHandler(repo, clock);

        var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() => accept.HandleAsync(new AcceptBookingInvitationCommand(PlatformActorId.New(), new BookingId(dto.BookingId), 1), CancellationToken.None));
        Assert.Equal("booking.invitation_not_found", stranger.Message);

        clock.Now = T0.AddHours(2);
        await accept.HandleAsync(new AcceptBookingInvitationCommand(student, new BookingId(dto.BookingId), 1), CancellationToken.None);

        var stored = Assert.Single(await repo.FindByActorSubjectAsync(student, CancellationToken.None));
        Assert.Equal(BookingStatus.Confirmed, stored.Status);
    }

    [Fact]
    public async Task DecliningAndWithdrawingFreeTheSeat()
    {
        var repo = new FakeBookingRepository();
        var clock = new Clock(T0);
        var teacher = PlatformActorId.New();
        var first = PlatformActorId.New();
        var second = PlatformActorId.New();
        var slot = SlotId.New();
        var invite = new InviteStudentToClassHandler(repo, clock);
        var a = await invite.HandleAsync(Invite(teacher, first, slot, capacity: 2), CancellationToken.None);
        var b = await invite.HandleAsync(Invite(teacher, second, slot, capacity: 2), CancellationToken.None);

        await new DeclineBookingInvitationHandler(repo, clock).HandleAsync(new DeclineBookingInvitationCommand(first, new BookingId(a.BookingId)), CancellationToken.None);
        var notTheTeacher = await Assert.ThrowsAsync<InvalidOperationException>(() => new WithdrawBookingInvitationHandler(repo, clock)
            .HandleAsync(new WithdrawBookingInvitationCommand(PlatformActorId.New(), new BookingId(b.BookingId)), CancellationToken.None));
        Assert.Equal("booking.invitation_not_found", notTheTeacher.Message);
        await new WithdrawBookingInvitationHandler(repo, clock).HandleAsync(new WithdrawBookingInvitationCommand(teacher, new BookingId(b.BookingId)), CancellationToken.None);

        var held = await repo.CountHeldInvitationsForSlotsAsync([slot], clock.Now, CancellationToken.None);
        Assert.False(held.ContainsKey(slot));
    }

    [Fact]
    public async Task TheSweepLapsesWhatIsDue_AndLeavesWhatIsNot()
    {
        var repo = new FakeBookingRepository();
        var clock = new Clock(T0);
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var slot = SlotId.New();
        await new InviteStudentToClassHandler(repo, clock).HandleAsync(Invite(teacher, student, slot), CancellationToken.None);
        var sweep = new ExpireBookingInvitationsHandler(repo, clock);

        Assert.Equal(0, await sweep.HandleAsync(new ExpireBookingInvitationsCommand(), CancellationToken.None));

        clock.Now = Deadline.AddMinutes(1);
        Assert.Equal(1, await sweep.HandleAsync(new ExpireBookingInvitationsCommand(), CancellationToken.None));
        Assert.Equal(BookingStatus.Cancelled, Assert.Single(await repo.FindByActorSubjectAsync(student, CancellationToken.None)).Status);
        Assert.Equal(0, await sweep.HandleAsync(new ExpireBookingInvitationsCommand(), CancellationToken.None));
    }
}
