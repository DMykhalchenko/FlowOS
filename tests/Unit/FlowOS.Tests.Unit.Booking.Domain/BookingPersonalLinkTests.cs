using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #9046 layer 3 — the hash of a guest's personal link token.
public sealed class BookingPersonalLinkTests
{
    private static readonly string AHash = new('a', BookingAggregate.PersonalLinkHashLength);

    private static BookingAggregate AConfirmedBooking()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: new DateTimeOffset(2026, 1, 13, 9, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        return booking;
    }

    [Fact]
    public void ANewBooking_HasNoPersonalLink() => Assert.Null(AConfirmedBooking().PersonalLinkHash);

    [Fact]
    public void IssuePersonalLink_KeepsTheHash()
    {
        var booking = AConfirmedBooking();

        booking.IssuePersonalLink(AHash);

        Assert.Equal(AHash, booking.PersonalLinkHash);
    }

    [Fact]
    public void IssuePersonalLink_Again_ReplacesTheHash()
    {
        var booking = AConfirmedBooking();
        booking.IssuePersonalLink(AHash);

        var next = new string('b', BookingAggregate.PersonalLinkHashLength);
        booking.IssuePersonalLink(next);

        Assert.Equal(next, booking.PersonalLinkHash);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    public void IssuePersonalLink_RefusesAHashOfTheWrongLength(string hash)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AConfirmedBooking().IssuePersonalLink(hash));

        Assert.Equal("booking.personal_link_hash_invalid", ex.Message);
    }

    [Fact]
    public void IssuePersonalLink_RefusesACancelledBooking()
    {
        var booking = AConfirmedBooking();
        booking.Cancel(new DateTimeOffset(2026, 1, 12, 10, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 13, 9, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(2), "student_cancelled");

        var ex = Assert.Throws<InvalidOperationException>(() => booking.IssuePersonalLink(AHash));

        Assert.Equal("booking.personal_link_requires_active", ex.Message);
    }

    [Fact]
    public void RevokePersonalLink_ForgetsTheHashAndTheReturnKeyThatHangsFromIt()
    {
        var booking = AConfirmedBooking();
        booking.IssuePersonalLink(AHash);
        booking.IssueReturnKey(new string('c', BookingAggregate.ReturnKeyHashLength), "sealed", new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(30));

        booking.RevokePersonalLink();

        Assert.Null(booking.PersonalLinkHash);
        Assert.Null(booking.ReturnKeyHash);
        Assert.Null(booking.ReturnKeySealedToken);
        Assert.Null(booking.ReturnKeyExpiresAtUtc);
    }

    [Fact]
    public void RevokePersonalLink_WorksOnACancelledBooking_WhichCannotTakeANewLink()
    {
        var booking = AConfirmedBooking();
        booking.IssuePersonalLink(AHash);
        booking.Cancel(new DateTimeOffset(2026, 1, 12, 10, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 13, 9, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(2), "student_cancelled");

        booking.RevokePersonalLink();

        Assert.Null(booking.PersonalLinkHash);
    }

    [Fact]
    public void RevokePersonalLink_OnABookingWithNoLink_ChangesNothing()
    {
        var booking = AConfirmedBooking();

        booking.RevokePersonalLink();

        Assert.Null(booking.PersonalLinkHash);
    }
}
