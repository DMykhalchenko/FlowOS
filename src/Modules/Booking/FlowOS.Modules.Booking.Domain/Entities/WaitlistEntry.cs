using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Booking.Domain.Entities;

public sealed class WaitlistEntry : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public WaitlistEntryId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ClientId ClientId { get; private set; }
    public SlotId SlotId { get; private set; }
    public WaitlistStatus Status { get; private set; }
    public int Position { get; private set; }
    public DateTimeOffset JoinedAtUtc { get; private set; }
    public DateTimeOffset? PromotedAtUtc { get; private set; }
    public DateTimeOffset? RemovedAtUtc { get; private set; }
    public string? RemovalReasonCode { get; private set; }

    // WHICH freed seat this promotion answered (#2575). A promotion is caused by exactly one
    // cancellation, and a cancellation frees exactly one seat — so this is the promotion's natural
    // key, and a UNIQUE INDEX on (TenantId, PromotedForBookingId) is what makes a redelivered
    // `BookingCancelled` promote nobody new.
    //
    // The guard cannot live in the capacity count, because a promotion deliberately takes no seat:
    // the seat is not held (owner ruling 2026-07-12) — whoever books first takes it. So on a replay
    // the slot still counts as having a free place, and without this key the reaction cheerfully
    // promotes the NEXT person in line, marking them Promoted for a seat already offered to someone
    // else and dropping them out of the queue forever.
    public BookingId? PromotedForBookingId { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private WaitlistEntry() { }

    private WaitlistEntry(
        WaitlistEntryId id, TenantId tenantId, ClientId clientId,
        SlotId slotId, int position, DateTimeOffset joinedAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        ClientId = clientId;
        SlotId = slotId;
        Position = position;
        JoinedAtUtc = joinedAtUtc;
        Status = WaitlistStatus.Queued;
    }

    public static WaitlistEntry Join(
        TenantId tenantId, ClientId clientId, SlotId slotId,
        bool slotAtCapacity, bool duplicateWaitlistEntry, int nextPosition)
    {
        if (!slotAtCapacity)
            throw new InvalidOperationException("booking.slot_not_at_capacity");

        if (duplicateWaitlistEntry)
            throw new InvalidOperationException("booking.duplicate_waitlist_entry");

        var entry = new WaitlistEntry(
            WaitlistEntryId.New(), tenantId, clientId, slotId, nextPosition, DateTimeOffset.UtcNow);
        entry._domainEvents.Add(new WaitlistEntryCreated(
            tenantId, entry.Id, clientId, slotId, nextPosition, DateTimeOffset.UtcNow));
        return entry;
    }

    // Returns false when the entry must be skipped (membership expired/frozen at promotion time).
    //
    // `promotedForBookingId` is the cancellation this promotion answers — see PromotedForBookingId.
    public bool TryPromote(bool membershipValid, BookingId promotedForBookingId)
    {
        if (Status != WaitlistStatus.Queued)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        if (!membershipValid)
            return false;

        Status = WaitlistStatus.Promoted;
        PromotedAtUtc = DateTimeOffset.UtcNow;
        PromotedForBookingId = promotedForBookingId;
        _domainEvents.Add(new WaitlistPromoted(TenantId, Id, ClientId, SlotId, DateTimeOffset.UtcNow));
        return true;
    }

    public void Remove(string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status != WaitlistStatus.Queued)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        Status = WaitlistStatus.Removed;
        RemovedAtUtc = DateTimeOffset.UtcNow;
        RemovalReasonCode = reasonCode;
    }
}
