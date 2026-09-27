using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #2602 — a promotion offered a seat and NEVER ENDED. If the invited person never came back, the seat stayed
// free and offered to nobody: the cancellation that freed it had already been answered (#2575's unique key),
// so nothing would ever fire for it again. Person #2 waited for a seat that was physically empty.
//
// Owner decision (2026-07-13): two hours, then back into the queue, moved by a background job.
public sealed class WaitlistPromotionExpiryTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly ClientId Client = new(Guid.NewGuid());
    private static readonly SlotId Slot = new(Guid.NewGuid());
    private static readonly BookingId FreedSeat = new(Guid.NewGuid());

    private static WaitlistEntry Promoted()
    {
        var entry = WaitlistEntry.Join(Tenant, Client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        entry.TryPromote(membershipValid: true, FreedSeat);
        return entry;
    }

    [Fact]
    public void APromotion_NowCarriesAnExpiry_TwoHoursOut()
    {
        var entry = Promoted();

        Assert.Equal(TimeSpan.FromHours(2), WaitlistEntry.PromotionWindow);
        Assert.NotNull(entry.PromotionExpiresAtUtc);
        Assert.Equal(
            entry.PromotedAtUtc!.Value + WaitlistEntry.PromotionWindow,
            entry.PromotionExpiresAtUtc!.Value);
    }

    [Fact]
    public void WithinTheWindow_TheOfferStillStands()
    {
        var entry = Promoted();
        var oneMinuteLeft = entry.PromotionExpiresAtUtc!.Value.AddMinutes(-1);

        Assert.False(entry.IsPromotionExpired(oneMinuteLeft));

        var ex = Assert.Throws<InvalidOperationException>(() => entry.ExpirePromotion(oneMinuteLeft));
        Assert.Equal("booking.promotion_not_yet_expired", ex.Message);
    }

    [Fact]
    public void WhenTheWindowLapses_ThePersonGoesBackIntoTheQueue_AtTheirPosition()
    {
        var entry = Promoted();
        var after = entry.PromotionExpiresAtUtc!.Value;

        entry.ExpirePromotion(after);

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Equal(1, entry.Position);          // missing a message is not forfeiting the relationship
        Assert.Null(entry.PromotedAtUtc);
        Assert.Null(entry.PromotionExpiresAtUtc);
    }

    // THE LOAD-BEARING ONE. `PromotedForBookingId` is UNIQUE per tenant (#2575) — that is what makes one
    // freed seat answerable exactly once. A lapsed promotion that KEPT the key would make that seat
    // answerable NEVER AGAIN: the very defect #2602 exists to fix, moved one layer down and made permanent.
    [Fact]
    public void ExpiringAPromotion_RELEASES_theFreedSeat_SoItCanBeOfferedAgain()
    {
        var entry = Promoted();
        Assert.Equal(FreedSeat, entry.PromotedForBookingId);

        var seat = entry.ExpirePromotion(entry.PromotionExpiresAtUtc!.Value);

        Assert.Equal(FreedSeat, seat);                  // the caller is told WHICH seat to re-offer…
        Assert.Null(entry.PromotedForBookingId);        // …and the unique key is free for the next promotion
    }

    [Fact]
    public void ExpiringAPromotion_SaysSo_AndNamesTheSeat()
    {
        var entry = Promoted();

        entry.ExpirePromotion(entry.PromotionExpiresAtUtc!.Value);

        var expired = Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionExpired>());
        Assert.Equal(FreedSeat, expired.FreedBookingId);
        Assert.Equal(Client, expired.ClientId);
        Assert.Equal(Slot, expired.SlotId);
    }

    // A person back in the queue can be promoted again — by the NEXT seat that frees, not by the one they
    // just let go (that exclusion is the application's job, PromoteFromWaitlistCommand.ExcludeEntryId).
    [Fact]
    public void AfterExpiry_TheEntryCanBePromotedAgainByAnotherCancellation()
    {
        var entry = Promoted();
        entry.ExpirePromotion(entry.PromotionExpiresAtUtc!.Value);

        var anotherSeat = new BookingId(Guid.NewGuid());
        var promoted = entry.TryPromote(membershipValid: true, anotherSeat);

        Assert.True(promoted);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
        Assert.Equal(anotherSeat, entry.PromotedForBookingId);
    }

    [Fact]
    public void ExpiringSomethingThatWasNeverPromoted_IsRefused()
    {
        var queued = WaitlistEntry.Join(Tenant, Client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => queued.ExpirePromotion(DateTimeOffset.UtcNow));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }

    // Expiring twice would return a second person to a queue they are already in — and, worse, would try to
    // release a key that is already released, re-offering a seat that has since been taken.
    [Fact]
    public void ExpiringTwice_IsRefused()
    {
        var entry = Promoted();
        var after = entry.PromotionExpiresAtUtc!.Value;
        entry.ExpirePromotion(after);

        var ex = Assert.Throws<InvalidOperationException>(() => entry.ExpirePromotion(after));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }
}
