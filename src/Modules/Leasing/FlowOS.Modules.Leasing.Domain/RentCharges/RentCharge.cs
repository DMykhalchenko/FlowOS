// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Domain.RentCharges;

// What one rented occurrence costs the teacher who taught it (DEC-094 rule 5, shaped by DEC-096).
//
// FlowOS RECORDS this obligation and never moves the money. Settling rent would make the platform the
// rail for a studio selling hall time — a second merchant relationship, a second public offer and the
// studio's ПРРО obligation on it — which is precisely the acquiring contour DEC-094 rule 6 keeps the
// platform out of, for the one relationship where it has no stake. So `Settled` means the LANDLORD
// says they were paid, in whatever way the two parties actually transact.
//
// ITenantOwned on the LANDLORD: the hall is theirs and they are the party owed, so the receivable is
// theirs and tenant isolation is not weakened for it. The payer is the one who may have no tenant at
// all, and travels as a subject VO (RentPayer) rather than a foreign key.
//
// It raises no trust event and reads none. Whether the rent was paid is a commercial fact between two
// parties; whether the room was as promised is a reputational one, and the `Space` edge (DEC-041)
// already answers the second. Collapsing them would let an unpaid invoice damage a studio's Space
// score, or a bad room reduce what is owed (DEC-094 rule 4).
public sealed class RentCharge : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public RentChargeId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public RentPayer Payer { get; private set; }

    // Which grant this charge arose under (DEC-098). A typed same-module id, not an opaque ref:
    // HostLease lives in this bounded context.
    public HostLeaseId LeaseId { get; private set; }

    // The occurrence this is the rent FOR, as the opaque string its raiser minted ("slot-<guid>" /
    // "occurrence-<guid>"). Leasing never parses it — the same discipline Order.SubjectRefs uses so
    // Payments knows nothing about Booking.
    public string OccurrenceRef { get; private set; } = string.Empty;

    // Copied from the lease's RateKopecks at the moment the charge is raised, never read live
    // (DEC-098): a later change to the lease must not retroactively alter a charge already issued.
    public long AmountKopecks { get; private set; }

    public RentChargeStatus Status { get; private set; }

    public DateTimeOffset RecordedAt { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }
    public DateTimeOffset? WaivedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? TerminalReasonCode { get; private set; }

    // Set when the rental this charge is for was cancelled AFTER its free-cancel window (D18-LC, DEC-237): the charge stays Due, so
    // the status says nothing about it, and Settle and Waive keep working. The mark survives both — a settled late cancellation is
    // still a late cancellation in the landlord's history. Null on every other charge.
    public DateTimeOffset? LateCancelledAt { get; private set; }
    public string? LateCancellationReasonCode { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private RentCharge() { }

    private RentCharge(
        RentChargeId id,
        TenantId tenantId,
        RentPayer payer,
        HostLeaseId leaseId,
        string occurrenceRef,
        long amountKopecks,
        DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Payer = payer;
        LeaseId = leaseId;
        OccurrenceRef = occurrenceRef;
        AmountKopecks = amountKopecks;
        Status = RentChargeStatus.Due;
        RecordedAt = now;
    }

    public static RentCharge Record(
        TenantId landlordTenantId,
        RentPayer payer,
        HostLeaseId leaseId,
        string occurrenceRef,
        long amountKopecks,
        DateTimeOffset now)
    {
        if (payer.IsUnowned)
            throw new InvalidOperationException("rent_charge.payer_required");

        if (!payer.IsCoherentWith(landlordTenantId))
            throw new InvalidOperationException("rent_charge.payer_is_the_landlord");

        if (string.IsNullOrWhiteSpace(occurrenceRef))
            throw new InvalidOperationException("rent_charge.occurrence_ref_required");

        // A rent of zero is not a charge — it is the absence of one, and recording it would put a row
        // in the landlord's receivables that can never be settled into anything. A forgiven charge is
        // Waive() on a real amount, which keeps what was given up visible (DEC-096).
        if (amountKopecks <= 0)
            throw new InvalidOperationException("rent_charge.amount_must_be_positive");

        var charge = new RentCharge(
            RentChargeId.New(), landlordTenantId, payer, leaseId, occurrenceRef, amountKopecks, now);

        charge.AddDomainEvent(new RentChargeRecorded(
            charge.Id, landlordTenantId, payer, leaseId, occurrenceRef, amountKopecks, now));

        return charge;
    }

    // The charge for a rented WINDOW (D18-C1, DEC-237): raised once, when the rental is confirmed, for the price snapshot taken then, and
    // keyed by the rental — not by the first class — so a class inside the window raises nothing. The ref is minted here and nowhere else,
    // so the raiser and the canceller cannot disagree about it; Leasing still never parses it.
    public static string RentalOccurrenceRef(Guid hallRentalRequestId) => $"rental-{hallRentalRequestId}";

    public static RentCharge RecordForRental(
        TenantId landlordTenantId,
        RentPayer payer,
        HostLeaseId leaseId,
        Guid hallRentalRequestId,
        long priceKopecks,
        DateTimeOffset now)
        => Record(landlordTenantId, payer, leaseId, RentalOccurrenceRef(hallRentalRequestId), priceKopecks, now);

    // The rental was cancelled too late to be free: the obligation stays, and says why. Only a charge that is still Due can be marked —
    // one already Settled or Waived asserts something the landlord has said, and a late cancellation does not rewrite it. Marking twice
    // changes nothing (the outbox delivers at least once).
    public void MarkLateCancelled(string reasonCode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("rent_charge.reason_code_required");

        RequireDue();

        if (LateCancelledAt is not null)
            return;

        LateCancelledAt = now;
        LateCancellationReasonCode = reasonCode;
        AddDomainEvent(new RentChargeLateCancelled(Id, TenantId, Payer, reasonCode, now, now));
    }

    // Only the LANDLORD settles (DEC-096). The money arrives at the studio, so only the studio can
    // attest that it did; a teacher's "I sent it" is a claim, not a settlement, and recording it as one
    // would make the row assert something FlowOS cannot observe. The aggregate cannot see the caller —
    // the row is tenant-owned by the landlord, so the tenant scope IS that enforcement, and the
    // application layer must not offer this to the payer.
    public void Settle(DateTimeOffset now)
    {
        RequireDue();

        Status = RentChargeStatus.Settled;
        SettledAt = now;
        AddDomainEvent(new RentChargeSettled(Id, TenantId, Payer, AmountKopecks, now));
    }

    public void Waive(string reasonCode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("rent_charge.reason_code_required");

        RequireDue();

        Status = RentChargeStatus.Waived;
        WaivedAt = now;
        TerminalReasonCode = reasonCode;
        AddDomainEvent(new RentChargeWaived(Id, TenantId, Payer, AmountKopecks, reasonCode, now));
    }

    public void Cancel(string reasonCode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("rent_charge.reason_code_required");

        RequireDue();

        Status = RentChargeStatus.Cancelled;
        CancelledAt = now;
        TerminalReasonCode = reasonCode;
        AddDomainEvent(new RentChargeCancelled(Id, TenantId, Payer, reasonCode, now));
    }

    private void RequireDue()
    {
        if (Status != RentChargeStatus.Due)
            throw new InvalidOperationException("rent_charge.already_terminal");
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
