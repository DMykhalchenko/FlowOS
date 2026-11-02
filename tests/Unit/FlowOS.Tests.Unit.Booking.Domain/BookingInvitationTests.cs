using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// DEC-394 (#9279): a teacher's booking of a student on the teacher's own class is an invitation the student accepts.
public sealed class BookingInvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddDays(5);
    private static readonly DateTimeOffset Deadline = Now.AddDays(4);

    private static Modules.Booking.Domain.Entities.Booking Invite(
        PlatformActorId? teacher = null, PlatformActorId? student = null, bool ownClass = true, bool open = true, bool studentIsInstructor = false, DateTimeOffset? deadline = null) =>
        Modules.Booking.Domain.Entities.Booking.InviteStudent(
            teacher ?? PlatformActorId.New(), student ?? PlatformActorId.New(), tenantOfPlace: null, SlotId.New(),
            ownClass, studentIsInstructor, open, ClassStart, Now, deadline ?? Deadline);

    [Fact]
    public void AnInvitationIsARequestedBookingWithItsFacts_AndRaisesOnlyBookingInvited()
    {
        var teacher = PlatformActorId.New();
        var booking = Invite(teacher);

        Assert.Equal(BookingStatus.Requested, booking.Status);
        Assert.True(booking.IsOpenInvitation);
        Assert.Equal(teacher.Value, booking.InvitedByActorId);
        Assert.Equal(Deadline, booking.InviteExpiresAtUtc);
        Assert.Single(booking.DomainEvents);
        Assert.IsType<BookingInvited>(booking.DomainEvents.Single());
    }

    [Fact]
    public void ATeacherCannotInviteThemselves()
    {
        var me = PlatformActorId.New();

        var ex = Assert.Throws<InvalidOperationException>(() => Invite(teacher: me, student: me));

        Assert.Equal("booking.cannot_invite_self", ex.Message);
    }

    [Fact]
    public void OnlyTheTeachersOwnClassCanBeOfferedInAnInvitation()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Invite(ownClass: false));

        Assert.Equal("booking.invitation_requires_own_class", ex.Message);
    }

    [Fact]
    public void AnInstructorOfTheClassIsNeverInvitedToIt()
    {
        Assert.Throws<InvalidOperationException>(() => Invite(studentIsInstructor: true));
    }

    [Fact]
    public void AClassThatIsNotOpenForBookingCannotBeOffered()
    {
        Assert.Equal("booking.slot_not_open_for_booking", Assert.Throws<InvalidOperationException>(() => Invite(open: false)).Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void TheDeadlineMustBeInTheFuture(int minutesFromNow)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Invite(deadline: Now.AddMinutes(minutesFromNow)));

        Assert.Equal("booking.invitation_deadline_invalid", ex.Message);
    }

    [Fact]
    public void TheDeadlineCannotFallAfterTheClassStarts()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Invite(deadline: ClassStart.AddMinutes(1)));

        Assert.Equal("booking.invitation_deadline_invalid", ex.Message);
    }

    [Fact]
    public void AcceptingConfirmsTheBooking_AndRecordsTheSource()
    {
        var booking = Invite();
        booking.ClearDomainEvents();

        booking.AcceptInvitation(remainingCapacity: 3, Now.AddHours(1));

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(BookingSource.TeacherInvitation, booking.Source);
        Assert.IsType<BookingConfirmed>(Assert.Single(booking.DomainEvents));
    }

    [Fact]
    public void AcceptingIntoAFullClassIsRefused_AndTheInvitationStaysOpen()
    {
        var booking = Invite();

        var ex = Assert.Throws<InvalidOperationException>(() => booking.AcceptInvitation(remainingCapacity: 0, Now.AddHours(1)));

        Assert.Equal("booking.class_is_full", ex.Message);
        Assert.True(booking.IsOpenInvitation);
    }

    [Fact]
    public void AcceptingAfterTheDeadlineIsRefused()
    {
        var booking = Invite();

        var ex = Assert.Throws<InvalidOperationException>(() => booking.AcceptInvitation(remainingCapacity: 3, Deadline));

        Assert.Equal("booking.invitation_expired", ex.Message);
    }

    [Fact]
    public void DecliningCancelsWithoutBookingCancelled()
    {
        var booking = Invite();
        booking.ClearDomainEvents();

        booking.DeclineInvitation(Now.AddHours(1));

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal("invitation_declined", booking.CancellationReasonCode);
        Assert.IsType<BookingInvitationDeclined>(Assert.Single(booking.DomainEvents));
    }

    [Fact]
    public void TheTeacherCanWithdrawAnOpenInvitation()
    {
        var booking = Invite();
        booking.ClearDomainEvents();

        booking.WithdrawInvitation(Now.AddHours(1));

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.IsType<BookingInvitationWithdrawn>(Assert.Single(booking.DomainEvents));
    }

    [Fact]
    public void ADeadlinePassedLapsesTheInvitation_AndBeforeItNothingHappens()
    {
        var booking = Invite();
        booking.ClearDomainEvents();

        Assert.False(booking.ExpireInvitation(Deadline.AddMinutes(-1)));
        Assert.True(booking.IsOpenInvitation);

        Assert.True(booking.ExpireInvitation(Deadline));
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal("invitation_expired", booking.CancellationReasonCode);
        Assert.IsType<BookingInvitationExpired>(Assert.Single(booking.DomainEvents));

        Assert.False(booking.ExpireInvitation(Deadline.AddHours(1)));
    }

    [Fact]
    public void AnAnsweredInvitationCannotBeAnsweredAgain()
    {
        var booking = Invite();
        booking.DeclineInvitation(Now.AddHours(1));

        Assert.Equal("booking.invalid_transition", Assert.Throws<InvalidOperationException>(() => booking.AcceptInvitation(3, Now.AddHours(2))).Message);
        Assert.Equal("booking.invalid_transition", Assert.Throws<InvalidOperationException>(() => booking.WithdrawInvitation(Now.AddHours(2))).Message);
    }

    [Fact]
    public void AnOrdinaryBookingIsNotAnInvitation_AndCannotBeAnsweredAsOne()
    {
        var ordinary = Modules.Booking.Domain.Entities.Booking.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, ClassStart, Now);

        Assert.False(ordinary.IsInvitation);
        Assert.False(ordinary.ExpireInvitation(Now.AddYears(1)));
        Assert.Equal("booking.invalid_transition", Assert.Throws<InvalidOperationException>(() => ordinary.DeclineInvitation(Now)).Message);
    }
}
