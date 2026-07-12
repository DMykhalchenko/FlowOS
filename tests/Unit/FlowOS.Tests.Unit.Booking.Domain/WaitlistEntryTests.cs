using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

public sealed class WaitlistEntryTests
{
    private static (TenantId, ClientId, SlotId) Ids() =>
        (TenantId.New(), ClientId.New(), SlotId.New());

    [Fact]
    public void Join_WhenSlotHasCapacity_ThrowsSlotNotAtCapacity()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: false, duplicateWaitlistEntry: false, nextPosition: 1));

        Assert.Equal("booking.slot_not_at_capacity", ex.Message);
    }

    [Fact]
    public void Join_WhenDuplicateEntry_ThrowsDuplicateWaitlistEntry()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: true, nextPosition: 1));

        Assert.Equal("booking.duplicate_waitlist_entry", ex.Message);
    }

    [Fact]
    public void Join_Valid_CreatesQueuedEntryWithEvent()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 3);

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Equal(3, entry.Position);
        var ev = entry.DomainEvents.OfType<WaitlistEntryCreated>().SingleOrDefault();
        Assert.NotNull(ev);
        Assert.Equal(tenantId, ev!.TenantId);
        Assert.Equal(3, ev.Position);
    }

    [Fact]
    public void TryPromote_WhenMembershipValid_PromotesAndEmitsEvent()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);

        var promoted = entry.TryPromote(membershipValid: true, BookingId.New());

        Assert.True(promoted);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
        Assert.NotNull(entry.PromotedAtUtc);
        Assert.NotNull(entry.DomainEvents.OfType<WaitlistPromoted>().SingleOrDefault());
    }

    // A promotion must say WHICH freed seat it answered (#2575) — it is the key a unique index uses to
    // refuse a second promotion for the same cancellation. Without it a redelivered BookingCancelled
    // promoted the next person in line, for a seat that was already offered to someone else.
    [Fact]
    public void TryPromote_RecordsTheCancellationItAnswered()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);
        var freedSeat = BookingId.New();

        entry.TryPromote(membershipValid: true, freedSeat);

        Assert.Equal(freedSeat, entry.PromotedForBookingId);
    }

    [Fact]
    public void TryPromote_WhenMembershipInvalid_AnswersNoSeat()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);

        entry.TryPromote(membershipValid: false, BookingId.New());

        // The seat was NOT answered — it must remain free for the next entry in the queue, and the key
        // must stay unclaimed so the unique index does not refuse that promotion.
        Assert.Null(entry.PromotedForBookingId);
    }

    [Fact]
    public void TryPromote_WhenMembershipInvalid_ReturnsFalseAndDoesNotChangeState()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);

        var promoted = entry.TryPromote(membershipValid: false, BookingId.New());

        Assert.False(promoted);
        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Null(entry.PromotedAtUtc);
    }

    [Fact]
    public void TryPromote_WhenAlreadyPromoted_ThrowsInvalidWaitlistTransition()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);
        entry.TryPromote(membershipValid: true, BookingId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => entry.TryPromote(membershipValid: true, BookingId.New()));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }

    [Fact]
    public void Remove_WhenQueued_SetsRemovedStatus()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);

        entry.Remove("client_requested");

        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Equal("client_requested", entry.RemovalReasonCode);
        Assert.NotNull(entry.RemovedAtUtc);
    }

    [Fact]
    public void Remove_WhenAlreadyPromoted_ThrowsInvalidWaitlistTransition()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);
        entry.TryPromote(membershipValid: true, BookingId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => entry.Remove("too_late"));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }
}
