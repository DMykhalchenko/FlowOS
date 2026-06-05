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

        var promoted = entry.TryPromote(membershipValid: true);

        Assert.True(promoted);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
        Assert.NotNull(entry.PromotedAtUtc);
        Assert.NotNull(entry.DomainEvents.OfType<WaitlistPromoted>().SingleOrDefault());
    }

    [Fact]
    public void TryPromote_WhenMembershipInvalid_ReturnsFalseAndDoesNotChangeState()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);

        var promoted = entry.TryPromote(membershipValid: false);

        Assert.False(promoted);
        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Null(entry.PromotedAtUtc);
    }

    [Fact]
    public void TryPromote_WhenAlreadyPromoted_ThrowsInvalidWaitlistTransition()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);
        entry.TryPromote(membershipValid: true);

        var ex = Assert.Throws<InvalidOperationException>(() => entry.TryPromote(membershipValid: true));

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
        entry.TryPromote(membershipValid: true);

        var ex = Assert.Throws<InvalidOperationException>(() => entry.Remove("too_late"));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }
}
