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

namespace FlowOS.Web.Leasing;

/// <summary>
/// #7387 / DEC-237 — a rental is billed ONCE, for its window, when it is confirmed: one <c>RentCharge</c> keyed
/// <c>rental-&lt;requestId&gt;</c>, for the price snapshot the confirmation took (1,5 h × 350 = 525 ₴, D18-C1). A class created inside
/// the window raises nothing: the lease a confirmation creates carries a zero per-class rate, which
/// <see cref="RentChargeOnScheduleCreatedHandler"/> already reads as «no charge», and the per-class path stays for grants that came from a
/// proposal and not from a request.
/// </summary>
/// <remarks>
/// In the Web layer for the reason the other rent handlers are: it reads the hall's <c>RentalTerms</c> and the outbox contract, and the
/// registration is the composition root's.
/// </remarks>
public sealed class RentChargeOnHallRentalConfirmedHandler : IOutboxEventHandler
{
    private readonly RecordRentChargeHandler _record;
    private readonly WaiveRentChargeHandler _waive;
    private readonly IRentalTermsRepository _terms;
    private readonly IHallRentalRequestRepository _requests;
    private readonly MarkRentChargeLateCancelledHandler _markLate;

    public RentChargeOnHallRentalConfirmedHandler(
        RecordRentChargeHandler record, WaiveRentChargeHandler waive, IRentalTermsRepository terms,
        IHallRentalRequestRepository requests, MarkRentChargeLateCancelledHandler markLate)
    {
        _record = record;
        _waive = waive;
        _terms = terms;
        _requests = requests;
        _markLate = markLate;
    }

    public string EventType => typeof(FlowOS.Modules.Leasing.Domain.Events.HallRentalConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ConfirmedPayload>(message.Payload);

        if (payload?.RequestId is null || payload.TenantId is null || payload.RequesterActorId is null || payload.HostLeaseId is null)
            throw new InvalidOperationException("outbox.hall_rental_confirmed_unreadable");

        // A free window raises no charge: RentCharge.Record refuses an amount of zero, and a rental with nothing owed has nothing to record.
        if (payload.PriceKopecks <= 0)
            return;

        var landlord = new TenantId(payload.TenantId.Value);
        var requester = new PlatformActorId(payload.RequesterActorId.Value);

        // #12371 — the cancellation may already have been handled, finding no charge: the outbox retries a failed row after the rows
        // behind it. The same rule as the cancellation's own: the landlord's or an in-time one raises nothing, a late one stays due.
        var request = await _requests
            .FindAsync(landlord, HallRentalRequestId.From(payload.RequestId.Value), cancellationToken)
            .ConfigureAwait(false);
        var cancelledAt = request is { Status: HallRentalStatus.Cancelled } ? request.CancelledAt : null;

        if (cancelledAt is { } at
            && (request!.CancelledBy == RentalParty.Landlord || RentalTerms.IsCancellationFree(request.FreeCancelHours, request.WindowStartUtc, at)))
        {
            return;
        }

        // Idempotent on the rental: a redelivery finds the charge that exists and returns it.
        var charge = await _record.HandleAsync(
            new RecordRentChargeCommand(
                landlord,
                RentPayer.Practitioner(requester),
                HostLeaseId.From(payload.HostLeaseId.Value),
                RentCharge.RentalOccurrenceRef(payload.RequestId.Value),
                payload.PriceKopecks),
            cancellationToken).ConfigureAwait(false);

        // «Безкоштовно для» (DEC-228): raised and forgiven, so the landlord's list keeps what was given up. A redelivery finds it terminal.
        var terms = await _terms.ResolveAsync(landlord, payload.HallId, cancellationToken).ConfigureAwait(false);
        if (terms is not null && terms.IsFreeFor(requester.Value) && charge.Status == RentChargeStatus.Due)
        {
            await _waive.HandleAsync(
                new WaiveRentChargeCommand(landlord, charge.Id, RentChargeOnScheduleCreatedHandler.FreeForReasonCode),
                cancellationToken).ConfigureAwait(false);
        }

        if (cancelledAt is { } lateAt && charge.Status == RentChargeStatus.Due)
        {
            await _markLate.HandleAsync(
                new MarkRentChargeLateCancelledCommand(
                    landlord, charge.Id, RentChargeOnHallRentalCancelledHandler.ReasonCodeFor(request!.ReasonCode), lateAt),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record ConfirmedPayload(
        GuidValue? RequestId, GuidValue? TenantId, GuidValue? RequesterActorId, Guid HallId, long PriceKopecks, GuidValue? HostLeaseId);

    private sealed record GuidValue(Guid Value);
}

/// <summary>
/// #7387 / D18-LC — the free-cancel rule runs on the RENTAL's cancellation, not on a class's. Earlier than the hall's FreeCancelHours before
/// the window → the charge is Cancelled (the obligation never arose); later → it stays Due and is marked late, with the reason. A
/// cancellation by the LANDLORD is never the teacher's lateness: the studio ending a rental owes nothing for it, however close to the start.
/// </summary>
public sealed class RentChargeOnHallRentalCancelledHandler : IOutboxEventHandler
{
    public const string InTimeReasonCode = "rental_cancelled_in_time";
    public const string ByLandlordReasonCode = "rental_cancelled_by_landlord";

    private readonly IRentChargeRepository _charges;
    private readonly IRentalTermsRepository _terms;
    private readonly CancelRentChargeHandler _cancel;
    private readonly MarkRentChargeLateCancelledHandler _markLate;

    public RentChargeOnHallRentalCancelledHandler(
        IRentChargeRepository charges,
        IRentalTermsRepository terms,
        CancelRentChargeHandler cancel,
        MarkRentChargeLateCancelledHandler markLate)
    {
        _charges = charges;
        _terms = terms;
        _cancel = cancel;
        _markLate = markLate;
    }

    public string EventType => typeof(FlowOS.Modules.Leasing.Domain.Events.HallRentalCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CancelledPayload>(message.Payload);

        if (payload?.RequestId is null || payload.TenantId is null)
            throw new InvalidOperationException("outbox.hall_rental_cancelled_unreadable");

        // Withdrawing a request nobody had answered: there was never a window to bill.
        if (!payload.WasConfirmed)
            return;

        var landlord = new TenantId(payload.TenantId.Value);
        var charge = await _charges
            .FindByOccurrenceAsync(landlord, RentCharge.RentalOccurrenceRef(payload.RequestId.Value), cancellationToken)
            .ConfigureAwait(false);

        // No charge: the window was free, or the confirmation has not been handled yet — it then reads this cancellation itself (#12371).
        // Already terminal is the SUCCESS case of a redelivery, and a Settled or Waived charge is left alone.
        if (charge is null || charge.Status != RentChargeStatus.Due)
            return;

        if (payload.By == RentalParty.Landlord)
        {
            await _cancel.HandleAsync(new CancelRentChargeCommand(landlord, charge.Id, ByLandlordReasonCode), cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // A row written before the snapshot existed carries no window; the agreed conditions are unknown, so nothing is judged
        // and the charge is left as it is rather than decided by a number nobody agreed to.
        if (payload.FreeCancelHours is not { } freeCancelHours)
            return;

        // The window the tenant agreed to at the request, not the terms in force now (DEC-362 B-4).
        if (RentalTerms.IsCancellationFree(freeCancelHours, payload.WindowStartUtc, payload.OccurredAt))
        {
            await _cancel.HandleAsync(new CancelRentChargeCommand(landlord, charge.Id, InTimeReasonCode), cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await _markLate.HandleAsync(
            new MarkRentChargeLateCancelledCommand(landlord, charge.Id, ReasonCodeFor(payload.ReasonCode), payload.OccurredAt),
            cancellationToken).ConfigureAwait(false);
    }

    // The reason is the caller's free text; RentCharge.LateCancellationReasonCode is varchar(256). Clamped, not left to the database, for the
    // reason RentChargeOnClassCancelledHandler gives: a column overflow would fail the whole message for every other subscriber.
    internal static string ReasonCodeFor(string? reasonCode) =>
        string.IsNullOrWhiteSpace(reasonCode) ? "rental_cancelled_late"
        : reasonCode.Length <= MaxReasonCodeLength ? reasonCode
        : reasonCode[..MaxReasonCodeLength];

    private const int MaxReasonCodeLength = 256;

    private sealed record CancelledPayload(
        GuidValue? RequestId, GuidValue? TenantId, Guid HallId, DateTimeOffset WindowStartUtc, int? FreeCancelHours, RentalParty By,
        bool WasConfirmed, string? ReasonCode, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
