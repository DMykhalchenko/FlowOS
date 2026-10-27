using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #7322 — a promoted client could neither take nor refuse the held seat through the domain; only expiry
// led out of Promoted. These are the two resolutions the «Взяти місце» ActionItem needs to be closed as done.
public sealed class WaitlistPromotionResolutionTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly ClientId Client = new(Guid.NewGuid());
    private static readonly SlotId Slot = new(Guid.NewGuid());
    private static readonly BookingId FreedSeat = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);

    private static WaitlistEntry Promoted()
    {
        var entry = WaitlistEntry.Join(Tenant, Client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Now.AddDays(1), nowUtc: Now.AddDays(-1), bookerHasActiveBooking: false);
        entry.TryPromote(membershipValid: true, FreedSeat, Now.AddDays(1), Now);
        return entry;
    }

    private static WaitlistEntry Queued() => WaitlistEntry.Join(Tenant, Client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Now.AddDays(1), nowUtc: Now.AddDays(-1), bookerHasActiveBooking: false);

    [Fact]
    public void Accepting_MovesToAccepted_AndRaisesTheEventWithTenantEntryClientSlot()
    {
        var entry = Promoted();

        entry.AcceptPromotion(Now.AddMinutes(10));

        Assert.Equal(WaitlistStatus.Accepted, entry.Status);
        var accepted = Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionAccepted>());
        Assert.Equal(Tenant, accepted.TenantId);
        Assert.Equal(entry.Id, accepted.EntryId);
        Assert.Equal(Client, accepted.ClientId);
        Assert.Equal(Slot, accepted.SlotId);
    }

    // The seat is answered AND taken: releasing the key would let a redelivered cancellation promote the next person.
    [Fact]
    public void Accepting_KeepsTheSeatKey_SoARedeliveredCancellationPromotesNobodyNew()
    {
        var entry = Promoted();

        entry.AcceptPromotion(Now.AddMinutes(10));

        Assert.Equal(FreedSeat, entry.PromotedForBookingId);
    }

    [Fact]
    public void AfterAccepting_ExpiryIsImpossible()
    {
        var entry = Promoted();
        var expiry = entry.PromotionExpiresAtUtc!.Value;
        entry.AcceptPromotion(Now.AddMinutes(10));

        Assert.False(entry.IsPromotionExpired(expiry.AddDays(1)));
        var ex = Assert.Throws<InvalidOperationException>(() => entry.ExpirePromotion(expiry.AddDays(1)));
        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }

    [Fact]
    public void Accepting_AfterTheWindowRanOut_IsRefused_EvenBeforeTheExpiryJobRuns()
    {
        var entry = Promoted();

        var ex = Assert.Throws<InvalidOperationException>(() => entry.AcceptPromotion(entry.PromotionExpiresAtUtc!.Value));

        Assert.Equal("booking.promotion_expired", ex.Message);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
    }

    [Fact]
    public void Declining_RemovesTheEntry_ReleasesTheSeat_AndSaysWhichSeat()
    {
        var entry = Promoted();

        var seat = entry.DeclinePromotion(Now.AddMinutes(5));

        Assert.Equal(FreedSeat, seat);
        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Equal("promotion_declined", entry.RemovalReasonCode);
        Assert.Null(entry.PromotedForBookingId);
        Assert.Null(entry.PromotionExpiresAtUtc);
        var declined = Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionDeclined>());
        Assert.Equal(Tenant, declined.TenantId);
        Assert.Equal(entry.Id, declined.EntryId);
        Assert.Equal(Client, declined.ClientId);
        Assert.Equal(Slot, declined.SlotId);
        Assert.Equal(FreedSeat, declined.FreedBookingId);
    }

    [Fact]
    public void AfterDeclining_ExpiryAndASecondResolutionAreImpossible()
    {
        var entry = Promoted();
        entry.DeclinePromotion(Now.AddMinutes(5));

        Assert.Equal("booking.invalid_waitlist_transition",
            Assert.Throws<InvalidOperationException>(() => entry.ExpirePromotion(Now.AddDays(1))).Message);
        Assert.Equal("booking.invalid_waitlist_transition",
            Assert.Throws<InvalidOperationException>(() => entry.AcceptPromotion(Now.AddMinutes(6))).Message);
        Assert.Equal("booking.invalid_waitlist_transition",
            Assert.Throws<InvalidOperationException>(() => entry.DeclinePromotion(Now.AddMinutes(6))).Message);
    }

    [Fact]
    public void AfterAccepting_ASecondResolutionIsRefused()
    {
        var entry = Promoted();
        entry.AcceptPromotion(Now.AddMinutes(5));

        Assert.Equal("booking.invalid_waitlist_transition",
            Assert.Throws<InvalidOperationException>(() => entry.AcceptPromotion(Now.AddMinutes(6))).Message);
        Assert.Equal("booking.invalid_waitlist_transition",
            Assert.Throws<InvalidOperationException>(() => entry.DeclinePromotion(Now.AddMinutes(6))).Message);
    }

    [Fact]
    public void ANeverPromotedEntry_CannotBeAcceptedOrDeclined()
    {
        var queued = Queued();

        Assert.Equal("booking.invalid_waitlist_transition",
            Assert.Throws<InvalidOperationException>(() => queued.AcceptPromotion(Now)).Message);
        Assert.Equal("booking.invalid_waitlist_transition",
            Assert.Throws<InvalidOperationException>(() => queued.DeclinePromotion(Now)).Message);
    }

    // Ordinals are persisted: Accepted was appended, nothing renumbered.
    [Fact]
    public void WaitlistStatus_OrdinalsAreStable()
    {
        Assert.Equal(0, (int)WaitlistStatus.Queued);
        Assert.Equal(1, (int)WaitlistStatus.Promoted);
        Assert.Equal(2, (int)WaitlistStatus.Removed);
        Assert.Equal(3, (int)WaitlistStatus.Accepted);
    }
}
