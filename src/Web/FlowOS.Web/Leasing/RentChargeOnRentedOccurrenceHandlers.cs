// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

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
    private readonly ILeasedHostGrantRepository _grants;
    private readonly RecordRentChargeHandler _record;

    public RentChargeOnScheduleCreatedHandler(ILeasedHostGrantRepository grants, RecordRentChargeHandler record)
    {
        _grants = grants;
        _record = record;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleCreated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ScheduleCreatedPayload>(message.Payload);

        if (payload?.TenantId is null || payload.SlotId is null || payload.Owner is null)
            throw new InvalidOperationException("outbox.schedule_created_unreadable");

        // A studio-owned class rents nothing: the venue and the earner are the same party, and a charge
        // would be the studio invoicing itself (RentPayer.IsCoherentWith refuses exactly that).
        if (payload.Owner.Kind != SlotOwnerKind.Practitioner)
            return;

        var landlord = new TenantId(payload.TenantId.Value);
        var actor = new PlatformActorId(payload.Owner.Id);

        var grants = await _grants
            .ListForActorAsync(landlord, actor, cancellationToken)
            .ConfigureAwait(false);

        // Resolved AT THE MOMENT OF CREATION, not at the class's start. That is the moment
        // CreateScheduleSlotHandler.ResolveOwnerAsync read to decide this slot was the practitioner's, so
        // reading the same moment here finds the same grant — and unlike DateTimeOffset.UtcNow it gives a
        // redelivery the same answer as the first delivery, which is what makes the charge reproducible.
        // A class booked beyond the lease's end is still rented under the lease that authorised it.
        var grant = grants
            .Where(g => g.AuthorisesAt(payload.OccurredAtUtc, new HallId(payload.HallId)))
            // Overlapping grants for one hall are possible (a renewal signed before the old one lapsed).
            // The most recently effective one is the rate the two parties last agreed; the id breaks a
            // remaining tie so the answer never depends on row order.
            .OrderByDescending(g => g.EffectiveFromUtc)
            .ThenBy(g => g.HostLeaseId)
            .FirstOrDefault();

        // No grant covering the creation: the slot says a practitioner owns it, so one existed then and
        // the projection has since dropped it (HostLeaseEnded removes the row). Nothing to charge
        // against — DEC-098 fixes the rate as of the grant, and a grant we cannot read has no rate.
        if (grant is null)
            return;

        // A free lease is not a forgiven one (DEC-096): recording zero would put a receivable on the
        // landlord's books that can never be settled into anything, and RentCharge.Record refuses it.
        // The absence of a charge IS the record of a free grant.
        if (grant.RateKopecks <= 0)
            return;

        await _record.HandleAsync(
            new RecordRentChargeCommand(
                landlord,
                RentPayer.Practitioner(actor),
                HostLeaseId.From(grant.HostLeaseId),
                OccurrenceRef.ForSlot(payload.SlotId.Value),
                grant.RateKopecks),
            cancellationToken).ConfigureAwait(false);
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
        Guid HallId,
        SlotOwnerPayload? Owner);

    private sealed record SlotOwnerPayload(SlotOwnerKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}

/// <summary>
/// DEC-096 — a cancelled occurrence never happened, so nothing was ever owed for it. Cancel, never Waive:
/// a waiver forgives a real debt and keeps what was given up visible.
/// </summary>
public sealed class RentChargeOnClassCancelledHandler : IOutboxEventHandler
{
    private readonly IRentChargeRepository _charges;
    private readonly CancelRentChargeHandler _cancel;

    public RentChargeOnClassCancelledHandler(IRentChargeRepository charges, CancelRentChargeHandler cancel)
    {
        _charges = charges;
        _cancel = cancel;
    }

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClassCancelledPayload>(message.Payload);

        if (payload?.TenantId is null || payload.SlotId is null)
            throw new InvalidOperationException("outbox.class_cancelled_unreadable");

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

        await _cancel.HandleAsync(
            new CancelRentChargeCommand(landlord, charge.Id, payload.ReasonCode ?? "occurrence_cancelled"),
            cancellationToken).ConfigureAwait(false);
    }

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
    public static string ForSlot(Guid slotId) => $"slot-{slotId}";
}
