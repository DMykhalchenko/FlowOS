// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Domain.Rentals;

// A teacher asks for a window of a studio's hall (DEC-228 item 1; the UI says «Забронювати», the code says a rental request
// so it is never mistaken for a class Booking). The studio confirms or declines, or the hall's RentalTerms confirm it on
// their own (Auto); either side may cancel.
//
// ITenantOwned on the LANDLORD, like RentCharge and HostLease: the hall and the decision are the studio's. The requester is a
// platform actor from outside the tenant, so it travels as a PlatformActorId, never a foreign key.
//
// Confirmation does NOT extend HostLeaseStatus. It creates an ordinary HostLease for the window (HostLease.GrantForRental), so
// the authorisation to create a class in the hall, the draft of that class (#7306) and the rent charge all reuse what exists.
// The PRICE is a snapshot taken at confirmation (D18-C1) and lives here; the lease carries a zero rate, because the window is
// billed once, as a charge on the window (#7387, DEC-237), not per class.
public sealed class HallRentalRequest : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public HallRentalRequestId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PlatformActorId RequesterActorId { get; private set; }

    // Scheduling's HallId as a bare Guid, compared and never interpreted (the discipline HostLease.HallId follows).
    public Guid HallId { get; private set; }

    public DateTimeOffset WindowStartUtc { get; private set; }
    public DateTimeOffset WindowEndUtc { get; private set; }

    // The free-cancel window of the terms in force when the request was made, hours before the window starts. A snapshot like the
    // price: the teacher agreed to THESE conditions, and a later change of the terms must not move them (DEC-362 B-4).
    public int FreeCancelHours { get; private set; }
    public HallRentalStatus Status { get; private set; }

    // Set at confirmation, null before it. The hour price of the hall's terms priced over THIS window, kopecks.
    public long? PriceKopecks { get; private set; }

    // The lease the confirmation created; null until then.
    public HostLeaseId? HostLeaseId { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public RentalParty? CancelledBy { get; private set; }
    public string? ReasonCode { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private HallRentalRequest() { }

    public static HallRentalRequest Request(
        TenantId landlordTenantId,
        PlatformActorId requesterActorId,
        Guid hallId,
        DateTimeOffset windowStartUtc,
        DateTimeOffset windowEndUtc,
        int freeCancelHours,
        DateTimeOffset now,
        TimeZoneInfo? studioZone = null,
        int minimumMinutes = RentalTerms.StepMinutes)
    {
        if (requesterActorId.Value == Guid.Empty)
            throw new InvalidOperationException("hall_rental.requester_required");

        if (hallId == Guid.Empty)
            throw new InvalidOperationException("hall_rental.hall_required");

        if (windowEndUtc <= windowStartUtc)
            throw new InvalidOperationException("hall_rental.invalid_window");

        if (freeCancelHours is < 0 or > RentalTerms.MaxFreeCancelHours)
            throw new InvalidOperationException("hall_rental.free_cancel_hours_invalid");

        // A window that has begun cannot be asked for: the hour is not offered after it started. This is stricter than a lease,
        // which tolerates «from today»; the horizon (six months, on the studio calendar) is the lease's own, asked here so a
        // request that could never be confirmed is refused at the door and not left Pending for a host to find out.
        if (windowStartUtc <= now)
            throw new InvalidOperationException("hall_rental.window_in_past");

        HostLease.EnsureWindowIsWithinReach(windowStartUtc, windowEndUtc, now, studioZone ?? TimeZoneInfo.Utc);

        // Asked as it is, never rounded: the window is the time and the sum the tenant agrees to (DEC-284 D28-K16).
        RentalTerms.EnsureOnStep(windowStartUtc, windowEndUtc, studioZone ?? TimeZoneInfo.Utc);

        // The host's own minimum (DEC-379): shorter is refused with its own key, not rounded up. The floor of one step is the one EnsureOnStep already asks.
        if (windowEndUtc - windowStartUtc < TimeSpan.FromMinutes(minimumMinutes))
            throw new InvalidOperationException("hall_rental.window_below_minimum");

        var request = new HallRentalRequest
        {
            Id = HallRentalRequestId.New(),
            TenantId = landlordTenantId,
            RequesterActorId = requesterActorId,
            HallId = hallId,
            WindowStartUtc = windowStartUtc,
            WindowEndUtc = windowEndUtc,
            FreeCancelHours = freeCancelHours,
            Status = HallRentalStatus.Pending,
            RequestedAt = now,
        };

        request._domainEvents.Add(new HallRentalRequested(
            request.Id, landlordTenantId, requesterActorId, hallId, windowStartUtc, windowEndUtc, now));

        return request;
    }

    // The caller prices the window from the hall's RentalTerms and creates the lease (HostLease.GrantForRental) in the same
    // unit of work; this records both on the request and raises the fact.
    public void Confirm(long priceKopecks, HostLeaseId hostLeaseId, DateTimeOffset now)
    {
        RequirePending();

        if (priceKopecks < 0)
            throw new InvalidOperationException("hall_rental.price_negative");

        // A Manual request can wait days for the host, and HostLease deliberately tolerates «from today». Without this a host could
        // confirm a window that began hours ago and give the teacher a price and an active lease on the past. Request asks the same
        // question at the door; this asks it again at the moment it matters, for the studio's click and for Auto alike.
        if (WindowStartUtc <= now)
            throw new InvalidOperationException("hall_rental.window_in_past");

        Status = HallRentalStatus.Confirmed;
        PriceKopecks = priceKopecks;
        HostLeaseId = hostLeaseId;
        DecidedAt = now;

        _domainEvents.Add(new HallRentalConfirmed(
            Id, TenantId, RequesterActorId, HallId, WindowStartUtc, WindowEndUtc, priceKopecks, hostLeaseId, now));
    }

    public void Decline(string reasonCode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("hall_rental.reason_code_required");

        RequirePending();

        Status = HallRentalStatus.Declined;
        DecidedAt = now;
        ReasonCode = reasonCode;

        _domainEvents.Add(new HallRentalDeclined(Id, TenantId, RequesterActorId, HallId, reasonCode, now));
    }

    // Either party, from Pending (withdrawing or retracting an unanswered request) or from Confirmed (cancelling a rental that
    // was granted — the operation of DEC-236 deals with the class first and then calls this). Anything already ended is final.
    public void Cancel(RentalParty by, string reasonCode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("hall_rental.reason_code_required");

        if (!Enum.IsDefined(by))
            throw new InvalidOperationException("hall_rental.party_invalid");

        RequireCancellable(now);

        var wasConfirmed = Status == HallRentalStatus.Confirmed;
        Status = HallRentalStatus.Cancelled;
        CancelledAt = now;
        CancelledBy = by;
        ReasonCode = reasonCode;

        _domainEvents.Add(new HallRentalCancelled(
            Id, TenantId, RequesterActorId, HallId, WindowStartUtc, WindowEndUtc, FreeCancelHours, by, wasConfirmed, reasonCode, now));
    }

    // #12077 — a confirmed rental whose window has begun has happened (or is happening): the hall was held, the teacher's classes in it
    // have started, and its rent is owed. Cancelling it now would cancel a still-Due charge for time already used and stop the class
    // cancellation half-way on a started class. A Pending request is only an ask, so withdrawing it stays possible at any time.
    // Public so the operation that cancels the classes first can ask the same question before it touches any of them.
    public void RequireCancellable(DateTimeOffset now)
    {
        if (Status is not (HallRentalStatus.Pending or HallRentalStatus.Confirmed))
            throw new InvalidOperationException("hall_rental.already_terminal");

        if (Status == HallRentalStatus.Confirmed && WindowStartUtc <= now)
            throw new InvalidOperationException("hall_rental.window_started");
    }

    // Strict overlap, like TimeRange.Overlaps: windows that abut (one ends when the next begins) do not overlap.
    public bool Overlaps(DateTimeOffset startUtc, DateTimeOffset endUtc) =>
        WindowStartUtc < endUtc && startUtc < WindowEndUtc;

    private void RequirePending()
    {
        if (Status != HallRentalStatus.Pending)
            throw new InvalidOperationException("hall_rental.not_pending");
    }
}
