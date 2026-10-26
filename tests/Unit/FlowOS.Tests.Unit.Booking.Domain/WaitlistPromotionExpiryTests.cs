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
        var entry = WaitlistEntry.Join(Tenant, Client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        entry.TryPromote(membershipValid: true, FreedSeat, DateTimeOffset.UtcNow.AddDays(1));
        return entry;
    }

    // ── #7676 / D50-S2 — the window floats with the start ──
    // Up to two hours, never past 30 minutes before the start; in the last two hours, 30 minutes flat; never
    // past the start itself. The boundaries are the ones the issue names (2 h, 2 h 30 min, 40 min) and the
    // joints between the branches.
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(24 * 60, 120)]   // a class tomorrow: the full two hours
    [InlineData(150, 120)]       // 2 h 30 min away: two hours end exactly 30 min before the start
    [InlineData(151, 120)]
    [InlineData(149, 119)]       // 2 h 29 min away: held until 30 min before the start
    [InlineData(125, 95)]
    [InlineData(121, 91)]
    [InlineData(120, 30)]        // two hours away: the last-two-hours rule — 30 minutes
    [InlineData(40, 30)]         // 40 min before the start
    [InlineData(30, 30)]
    [InlineData(20, 20)]         // less than 30 min: not past the start itself
    public void TheWindow_FollowsTheStart(int minutesToStart, int expectedWindowMinutes)
    {
        var window = WaitlistEntry.WindowFor(Now, Now.AddMinutes(minutesToStart));

        Assert.Equal(TimeSpan.FromMinutes(expectedWindowMinutes), window);
    }

    [Fact]
    public void TheWindow_OfAClassThatHasBegun_IsZero_AndTheEntryRefusesTheOffer()
    {
        Assert.Equal(TimeSpan.Zero, WaitlistEntry.WindowFor(Now, Now.AddMinutes(-1)));

        var entry = WaitlistEntry.Join(Tenant, Client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, nowUtc: Now.AddDays(-1), bookerHasActiveBooking: false, slotStartUtc: Now.AddMinutes(-1).AddDays(1));
        var ex = Assert.Throws<InvalidOperationException>(() =>
            entry.TryPromote(membershipValid: true, FreedSeat, slotStartUtc: Now.AddMinutes(-1), nowUtc: Now));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    [Fact]
    public void APromotion_ForAClassInForty_Minutes_ExpiresThirtyMinutesOut_AndTheEventCarriesIt()
    {
        var entry = WaitlistEntry.Join(Tenant, Client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, nowUtc: Now.AddDays(-1), bookerHasActiveBooking: false, slotStartUtc: Now.AddMinutes(40));

        entry.TryPromote(membershipValid: true, FreedSeat, slotStartUtc: Now.AddMinutes(40), nowUtc: Now);

        Assert.Equal(Now.AddMinutes(30), entry.PromotionExpiresAtUtc);
        var promoted = Assert.IsType<WaitlistPromoted>(entry.DomainEvents.Last());
        Assert.Equal(Now.AddMinutes(30), promoted.PromotionExpiresAtUtc);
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
        var promoted = entry.TryPromote(membershipValid: true, anotherSeat, DateTimeOffset.UtcNow.AddDays(1));

        Assert.True(promoted);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
        Assert.Equal(anotherSeat, entry.PromotedForBookingId);
    }

    [Fact]
    public void ExpiringSomethingThatWasNeverPromoted_IsRefused()
    {
        var queued = WaitlistEntry.Join(Tenant, Client, Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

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
