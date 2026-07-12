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
    public bool TryPromote(bool membershipValid)
    {
        if (Status != WaitlistStatus.Queued)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        if (!membershipValid)
            return false;

        Status = WaitlistStatus.Promoted;
        PromotedAtUtc = DateTimeOffset.UtcNow;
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
