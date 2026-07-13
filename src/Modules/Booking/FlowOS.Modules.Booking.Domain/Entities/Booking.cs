using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Booking.Domain.Entities;

public sealed class Booking : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public BookingId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ClientId ClientId { get; private set; }
    public SlotId SlotId { get; private set; }
    public BookingStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public DateTimeOffset? ConfirmedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public string? CancellationReasonCode { get; private set; }

    // First-touch UTM/referrer attribution captured client-side on the booking visitor's first
    // landing, threaded through to the moment of conversion (docs/architecture/
    // seo-analytics-attribution.md). Null when the visitor arrived with no campaign context.
    public AttributionInfo? Attribution { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private Booking() { }

    private Booking(BookingId id, TenantId tenantId, ClientId clientId, SlotId slotId, DateTimeOffset requestedAtUtc, AttributionInfo? attribution)
    {
        Id = id;
        TenantId = tenantId;
        ClientId = clientId;
        SlotId = slotId;
        RequestedAtUtc = requestedAtUtc;
        Status = BookingStatus.Requested;
        Attribution = attribution;
    }

    public static Booking Create(TenantId tenantId, ClientId clientId, SlotId slotId, bool tenantSuspended, AttributionInfo? attribution = null)
    {
        if (tenantSuspended)
        {
            throw new InvalidOperationException("tenant.suspended");
        }

        var booking = new Booking(BookingId.New(), tenantId, clientId, slotId, DateTimeOffset.UtcNow, attribution);
        booking.AddEvent(new BookingCreated(tenantId, booking.Id, clientId, slotId, DateTimeOffset.UtcNow));
        return booking;
    }

    public void Confirm(int remainingCapacity, bool duplicateActiveBooking)
    {
        if (Status == BookingStatus.Cancelled)
        {
            throw new InvalidOperationException("booking.invalid_transition");
        }

        if (duplicateActiveBooking)
        {
            throw new InvalidOperationException("booking.duplicate_active_booking");
        }

        if (remainingCapacity <= 0)
        {
            throw new InvalidOperationException("booking.class_is_full");
        }

        Status = BookingStatus.Confirmed;
        ConfirmedAtUtc = DateTimeOffset.UtcNow;
        AddEvent(new BookingConfirmed(TenantId, Id, DateTimeOffset.UtcNow));
    }

    public void Cancel(DateTimeOffset nowUtc, DateTimeOffset classStartUtc, TimeSpan cancellationWindow, string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        var cancellationDeadline = classStartUtc - cancellationWindow;
        if (nowUtc > cancellationDeadline)
        {
            throw new InvalidOperationException("booking.cancellation_window_expired");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = reasonCode;
        AddEvent(new BookingCancelled(TenantId, Id, ClientId, SlotId, nowUtc, reasonCode));
    }

    private void AddEvent(object @event)
    {
        _domainEvents.Add(@event);
    }
}
