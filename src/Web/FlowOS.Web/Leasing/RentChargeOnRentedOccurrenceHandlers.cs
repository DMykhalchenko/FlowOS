// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Leasing;

/// <summary>
/// #4647 / DEC-094 rule 5 — a class created under a live host grant owes the venue its fixed per-slot
/// rent. This is the raiser: the missing half between the RentCharge aggregate (#4625) and the grant
/// that carries the rate (#4626).
/// </summary>
/// <remarks>
/// In the Web layer because it needs both modules and neither may reference the other — the same reason
/// LeasedHostGrantOnLeaseActivatedHandler lives here.
/// </remarks>
public sealed class RentChargeOnScheduleCreatedHandler : IOutboxEventHandler
{
    // The reason a charge is waived because the teacher is on the hall's «Безкоштовно для» list.
    public const string FreeForReasonCode = "free_for_listed";

    private readonly ILeasedHostGrantRepository _grants;
    private readonly IRentalTermsRepository _terms;
    private readonly RecordRentChargeHandler _record;
    private readonly WaiveRentChargeHandler _waive;
    private readonly IScheduleSlotRepository _slots;
    private readonly ILogger<RentChargeOnScheduleCreatedHandler> _logger;

    public RentChargeOnScheduleCreatedHandler(
        ILeasedHostGrantRepository grants,
        IRentalTermsRepository terms,
        RecordRentChargeHandler record,
        WaiveRentChargeHandler waive,
        IScheduleSlotRepository slots,
        ILogger<RentChargeOnScheduleCreatedHandler> logger)
    {
        _grants = grants;
        _terms = terms;
        _record = record;
        _waive = waive;
        _slots = slots;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleCreated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ScheduleCreatedPayload>(message.Payload);

        if (payload?.SlotId is null || payload.Owner is null)
            throw new InvalidOperationException("outbox.schedule_created_unreadable");

        // #4952/DEC-109 — a venue-less slot has no landlord tenant and no hall to authorise a rent
        // charge against; DEC-094 rule 5's rent charge is specifically the hoteling case (a
        // practitioner-owned class inside a STUDIO'S OWN hall), which needs both. Neither is missing
        // data here — they are legitimate nulls on the event, not the "unreadable" shape above.
        if (payload.TenantId is null || payload.HallId is null)
            return;

        // A studio-owned class rents nothing: the venue and the earner are the same party, and a charge
        // would be the studio invoicing itself (RentPayer.IsCoherentWith refuses exactly that).
        if (payload.Owner.Kind != SlotOwnerKind.Practitioner)
            return;

        var landlord = new TenantId(payload.TenantId.Value);
        var actor = new PlatformActorId(payload.Owner.Id);

        // #4653 — the creation's own instant, handed to the query as well as to AuthorisesAt below. This is
        // the caller the window filter had to be a parameter for: asking the repository for grants live NOW
        // would drop exactly the redelivered creation whose lease has since lapsed, which is the case the
        // warning further down exists to make visible.
        var grants = await _grants
            .ListForActorAsync(landlord, actor, payload.OccurredAtUtc, cancellationToken)
            .ConfigureAwait(false);

        // Resolved AT THE MOMENT OF CREATION, not at the class's start: a class booked beyond the lease's
        // end is still rented under the lease that authorised it, and reading `start` would leave it
        // practitioner-owned and charged to nobody. Unlike DateTimeOffset.UtcNow it also gives a
        // redelivery the same answer as the first delivery, which is what makes the charge reproducible.
        //
        // NEARLY the same instant CreateScheduleSlotHandler.ResolveOwnerAsync read to decide the slot was
        // the practitioner's, not exactly it: that handler calls DateTimeOffset.UtcNow and CreateCore then
        // stamps OccurredAtUtc from its own. A grant whose EffectiveToUtc falls in that microsecond gap
        // yields a practitioner-owned slot this handler declines to charge for — which the warning below
        // is what makes visible rather than silent.
        var grant = grants
            .Where(g => g.AuthorisesAt(payload.OccurredAtUtc, new HallId(payload.HallId.Value)))
            // Overlapping grants for one hall are possible (a renewal signed before the old one lapsed).
            // The most recently effective one is the rate the two parties last agreed; the id breaks a
            // remaining tie so the answer never depends on row order.
            .OrderByDescending(g => g.EffectiveFromUtc)
            .ThenBy(g => g.HostLeaseId)
            .FirstOrDefault();

        // No grant covering the creation: the slot says a practitioner owns it, so one existed then and the
        // projection no longer offers it. Two ways that happens, and #4652 changed the first of them —
        // HostLeaseEnded TOMBSTONES the row rather than deleting it (an ended grant authorises nothing at
        // any instant, deliberately, so this path is reached exactly as it was when the row was removed);
        // or the row is simply outside the window at the instant asked about. Nothing to charge against —
        // DEC-098 fixes the rate as of the grant, and a grant we cannot read has no rate.
        //
        // Logged rather than returned in silence: this is a receivable the landlord is owed and will
        // never be billed for, and a bare `return` makes it indistinguishable from the ordinary
        // studio-owned case in every log and metric — which is the shape of defect that survives for
        // months because nothing ever looks wrong.
        if (grant is null)
        {
            _logger.LogWarning(
                "Rent unbilled: slot {SlotId} in tenant {TenantId} is owned by practitioner {ActorId}, "
                + "but no leased host grant covers hall {HallId} at {OccurredAtUtc}.",
                payload.SlotId.Value, landlord.Value, actor.Value, payload.HallId, payload.OccurredAtUtc);
            return;
        }

        // A free lease is not a forgiven one (DEC-096): recording zero would put a receivable on the
        // landlord's books that can never be settled into anything, and RentCharge.Record refuses it.
        // The absence of a charge IS the record of a free grant.
        if (grant.RateKopecks <= 0)
            return;

        // #12371 — the cancellation may already have been handled, finding no charge: the outbox retries a failed row after the rows
        // behind it. A late cancellation keeps its obligation, so only a free one raises nothing. The slot keeps no cancellation time;
        // UpdatedAt is at or after it, so a doubt keeps the charge.
        var slot = await _slots
            .FindAsync(new ScheduleSlotId(payload.SlotId.Value), landlord, cancellationToken)
            .ConfigureAwait(false);

        if (slot is { Status: ScheduleSlotStatus.Cancelled })
        {
            var window = await _terms.ResolveAsync(landlord, slot.HallId?.Value, cancellationToken).ConfigureAwait(false);
            if (window is null || slot.TimeRange is not { } range || window.IsFreeToCancel(range.StartUtc, slot.UpdatedAt))
                return;
        }

        var charge = await _record.HandleAsync(
            new RecordRentChargeCommand(
                landlord,
                RentPayer.Practitioner(actor),
                HostLeaseId.From(grant.HostLeaseId),
                OccurrenceRef.ForSlot(payload.SlotId.Value),
                grant.RateKopecks),
            cancellationToken).ConfigureAwait(false);

        // «Безкоштовно для» (DEC-228): the teacher is named in the hall's terms, so the obligation is raised
        // and then forgiven — Waived keeps what was given up visible in the landlord's list, which not
        // raising it would not (DEC-096). A redelivery finds the charge already terminal and leaves it.
        var terms = await _terms
            .ResolveAsync(landlord, payload.HallId, cancellationToken)
            .ConfigureAwait(false);

        if (terms is not null && terms.IsFreeFor(actor.Value) && charge.Status == RentChargeStatus.Due)
        {
            await _waive.HandleAsync(
                new WaiveRentChargeCommand(landlord, charge.Id, FreeForReasonCode),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record ScheduleCreatedPayload(
        GuidValue? TenantId,
        GuidValue? SlotId,
        DateTimeOffset OccurredAtUtc,
        int Capacity,
        string? Title,
        DateTimeOffset StartUtc,
        DateTimeOffset EndUtc,
        string? Location,
        Guid? HallId,
        SlotOwnerPayload? Owner);

    private sealed record SlotOwnerPayload(SlotOwnerKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}

/// <summary>
/// DEC-096, narrowed by DEC-228 item 4 — a class cancelled EARLY never happened, so nothing was owed for
/// it: Cancel, never Waive, because a waiver forgives a real debt and keeps what was given up visible. A class
/// cancelled later than the hall's FreeCancelHours before its start keeps its obligation (the room was held
/// for it): the charge stays Due, and the landlord settles or waives it by hand.
/// </summary>
public sealed class RentChargeOnClassCancelledHandler : IOutboxEventHandler
{
    private readonly IRentChargeRepository _charges;
    private readonly IRentalTermsRepository _terms;
    private readonly IScheduleSlotRepository _slots;
    private readonly CancelRentChargeHandler _cancel;
    private readonly ILogger<RentChargeOnClassCancelledHandler> _logger;

    public RentChargeOnClassCancelledHandler(
        IRentChargeRepository charges,
        IRentalTermsRepository terms,
        IScheduleSlotRepository slots,
        CancelRentChargeHandler cancel,
        ILogger<RentChargeOnClassCancelledHandler> logger)
    {
        _charges = charges;
        _terms = terms;
        _slots = slots;
        _cancel = cancel;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClassCancelledPayload>(message.Payload);

        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_cancelled_unreadable");

        // #4952/DEC-109 — a venue-less slot has no landlord tenant, so nothing was ever rented under
        // this cancellation; a null TenantId here is the same legitimate case RentChargeOnScheduleCreatedHandler
        // above already skips, not malformed data.
        if (payload.TenantId is null)
            return;

        var landlord = new TenantId(payload.TenantId.Value);

        var charge = await _charges
            .FindByOccurrenceAsync(landlord, OccurrenceRef.ForSlot(payload.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);

        // Nothing was rented — the overwhelmingly common case, since most classes are the studio's own.
        if (charge is null)
            return;

        // Already terminal is the SUCCESS case, not an error: the outbox delivers at least once, and
        // RentCharge.Cancel refuses a second terminal transition. A settled or waived charge is likewise
        // left alone — cancelling one would rewrite a fact the landlord already asserted.
        if (charge.Status != RentChargeStatus.Due)
            return;

        // The start is read from the slot, not carried on ClassCancelled: the event is a fact about the
        // cancellation, and a class moved after its charge was raised would make a start copied onto the
        // charge stale. A slot that cannot be read (it should always exist — a cancelled slot is kept) keeps
        // the behaviour this handler had before the window: the charge is cancelled, and the log says so.
        var slot = await _slots
            .FindAsync(new ScheduleSlotId(payload.SlotId.Value), landlord, cancellationToken)
            .ConfigureAwait(false);

        if (slot?.TimeRange is not { } classRange)
        {
            _logger.LogWarning(
                "Rent charge {ChargeId} cancelled without the free-cancel window: slot {SlotId} of tenant {TenantId} "
                + "could not be read.",
                charge.Id, payload.SlotId.Value, landlord.Value);
        }
        else
        {
            var terms = await _terms
                .ResolveAsync(landlord, slot.HallId?.Value, cancellationToken)
                .ConfigureAwait(false);

            // No terms, no window (DEC-362 B-1): a studio that never set any asked for no free-cancel rule, and the domain
            // does not invent one, so the charge is cancelled as it was before the window existed.
            if (terms is not null && !terms.IsFreeToCancel(classRange.StartUtc, payload.CancelledAtUtc))
                return;
        }

        await _cancel.HandleAsync(
            new CancelRentChargeCommand(landlord, charge.Id, ReasonCodeFor(payload.ReasonCode)),
            cancellationToken).ConfigureAwait(false);
    }

    // ClassCancelled's ReasonCode is UNBOUNDED free text: ScheduleSlot.Cancel only refuses null/blank,
    // the slot never stores it, and the 120-character cap is `maxlength` on SlotDetail's input — i.e.
    // client-side only. RentCharge.TerminalReasonCode is varchar(256), and this handler is the first
    // consumer to write that text into a length-limited column.
    //
    // Clamped rather than left to the database, because the cost is not this charge: a DbUpdateException
    // here fails the whole ClassCancelled MESSAGE, and OutboxDrainer runs a message's subscribers in one
    // try block — so the calendar removal and the studio announcement behind this handler would never run
    // for that cancellation, five times over, and then the message is abandoned. A truncated reason on
    // one row is a far smaller loss than that, and a consumer must not poison a shared message with
    // another module's free text.
    private static string ReasonCodeFor(string? reasonCode) =>
        string.IsNullOrWhiteSpace(reasonCode) ? "occurrence_cancelled"
        : reasonCode.Length <= MaxReasonCodeLength ? reasonCode
        : reasonCode[..MaxReasonCodeLength];

    // RentCharge.TerminalReasonCode's mapped length (LeasingDbContext).
    private const int MaxReasonCodeLength = 256;

    private sealed record ClassCancelledPayload(
        GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset CancelledAtUtc, string? ReasonCode, bool WasBookingOpen);

    private sealed record GuidValue(Guid Value);
}

/// <summary>
/// The one place the occurrence ref for a schedule slot is minted, so the raiser and the canceller cannot
/// disagree about the idempotency key that ties them together. Leasing never parses it (RentCharge holds
/// it as an opaque string); this is the caller's side of that contract.
/// </summary>
internal static class OccurrenceRef
{
    private const string SlotPrefix = "slot-";

    public static string ForSlot(Guid slotId) => $"{SlotPrefix}{slotId}";

    // #6328 — the inverse, kept beside the mint so the two cannot drift: the lease sheet lists the classes a
    // paid lease CHARGED for, and a charge is the only record of which lease authorised a class (the grant is
    // resolved at the creation instant, which the slot itself does not store). Leasing still never parses it.
    public static bool TryGetSlotId(string occurrenceRef, out Guid slotId)
    {
        slotId = Guid.Empty;
        return occurrenceRef.StartsWith(SlotPrefix, StringComparison.Ordinal)
            && Guid.TryParse(occurrenceRef.AsSpan(SlotPrefix.Length), out slotId);
    }
}
