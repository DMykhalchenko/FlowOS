// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Booking;

// The outcome of a reschedule (#2847). Reschedule is not a domain command — it is an orchestrated
// cancel-then-rebook, and its honesty lives in these branches: each is a real end-state the UI must
// distinguish, because "it moved" and "the new slot was full so nothing moved" look identical to a
// screenshot but are opposite to the student holding the booking.
public enum RescheduleOutcome
{
    // New booking created AND the original released. The move happened.
    Rescheduled,
    // The new slot is full: NO new booking was made and the original is untouched. The UI offers the
    // new slot's waitlist — the original is kept until a real new booking exists (AC: full → waitlist,
    // never lose the spot).
    NewSlotFull,
    // The new booking failed for a non-capacity reason: the original is intact. The UI surfaces recovery.
    NewBookingFailed,
    // The new booking was created but the original could not be released (e.g. the original class has
    // already begun). The student now holds BOTH — told to cancel the original manually. Never silent.
    OriginalNotReleased,
    // A referenced slot no longer exists.
    NotFound,
}

public interface IRescheduleClient
{
    // The tenant's bookable future slots to move to — the original excluded, only slots with room
    // (a full slot cannot be a reschedule target; the orchestration's NewSlotFull covers a fill-in-between
    // race). Pre-seeds the reschedule step so the student picks from the same studio's real availability.
    Task<IReadOnlyList<AvailableSlotDto>> GetCandidateSlotsAsync(
        Guid tenantId, Guid excludeSlotId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    // Move the actor's confirmed booking from originalSlotId to newSlotId. new-booking-FIRST: the new
    // booking is created before the original is cancelled, so a failed rebook never loses the spot.
    Task<RescheduleOutcome> RescheduleAsync(
        Guid originalSlotId,
        Guid originalBookingId,
        Guid newSlotId,
        PlatformActorId actor,
        string email,
        CancellationToken cancellationToken);
}

// ADR-0014-native (#2454): every command runs in its own IServiceScopeFactory child scope, so the two
// writes (create-new, cancel-original) never share — and race on — the one circuit-scoped DbContext.
// The ordering is the invariant: CreateBooking(new) commits in its own transaction FIRST; only on its
// success does CancelBooking(original) run. There is no compensating "un-cancel" in the aggregate, so
// the reverse order could strand a student with no spot at all.
public sealed class RescheduleClient : IRescheduleClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RescheduleClient> _logger;

    public RescheduleClient(IServiceScopeFactory scopeFactory, ILogger<RescheduleClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<AvailableSlotDto>> GetCandidateSlotsAsync(
        Guid tenantId, Guid excludeSlotId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tid = new TenantId(tenantId);

        // Scheduling owns the slots but not the confirmed count (that lives in Booking) — the count is
        // supplied as a delegate, composed here in the Web layer, never joined inside a module (#1904).
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var slots = await sp.GetRequiredService<GetAvailableSlotsHandler>()
            .HandleAsync(
                new GetAvailableSlotsQuery(tid, fromUtc, toUtc),
                slotId => bookings.CountConfirmedForSlotAsync(tid, new SlotId(slotId), cancellationToken),
                cancellationToken)
            .ConfigureAwait(false);

        return slots.Where(s => s.Id != excludeSlotId).ToList();
    }

    public async Task<RescheduleOutcome> RescheduleAsync(
        Guid originalSlotId,
        Guid originalBookingId,
        Guid newSlotId,
        PlatformActorId actor,
        string email,
        CancellationToken cancellationToken)
    {
        // 1. New booking first — its own scope. A full new slot leaves the original untouched (waitlist),
        //    any other failure leaves the original intact (recovery).
        var created = await CreateOnNewSlotAsync(originalBookingId, newSlotId, actor, email, cancellationToken).ConfigureAwait(false);
        if (created != RescheduleOutcome.Rescheduled)
            return created;

        // 2. New booking exists — release the original in its own scope. O-2 default A: the original's
        //    cancellation window is WAIVED for a reschedule (window = zero), so a move is not blocked by
        //    the same lead-time a plain cancellation enforces; a class that has already STARTED is still
        //    refused (now > start), which surfaces as OriginalNotReleased rather than a silent both-held.
        return await CancelOriginalAsync(originalSlotId, originalBookingId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<RescheduleOutcome> CreateOnNewSlotAsync(
        Guid originalBookingId, Guid newSlotId, PlatformActorId actor, string email, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(newSlotId)), cancellationToken)
            .ConfigureAwait(false);
        // #4952 — a venue-less slot has no tenant to book a CRM client/membership/order against yet
        // (out of this issue's scope); treated the same as a not-found target rather than crashing.
        if (detail is null || detail.TenantId is not { } newTenantIdValue)
            return RescheduleOutcome.NotFound;

        var tenantId = new TenantId(newTenantIdValue);
        var crmClientId = await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(
                await sp.GetRequiredService<ILinkedClientCommandLookup>().ForAsync(tenantId, actor, cancellationToken).ConfigureAwait(false),
                cancellationToken)
            .ConfigureAwait(false);

        // #3096 — null means pay-per-class, not a failure.
        var membershipId = await sp.GetRequiredService<UsableMembershipLookup>()
            .FindForAsync(tenantId, crmClientId.Value, cancellationToken)
            .ConfigureAwait(false);

        BookingDto created;
        try
        {
            created = await sp.GetRequiredService<CreateBookingHandler>()
                .HandleAsync(
                    // #5569 — a MOVE, not a new sale: this door does not charge, and must not. The money
                    // rides the original order, and a second charge under the new booking's key is exactly
                    // what ADR-0017/#3443 exist to prevent. Door register:
                    // FlowOS.Web.Payments.BookingPaymentFlow.
                    // #3006 — a move onto a class you teach is the same seat as booking it outright.
                    // #3067 — the target slot's own start. Previously bounded only indirectly, by the
                    // caller passing `fromUtc = now` when listing candidates: a window bound, not a guard,
                    // and correct only by accident of that one caller's argument.
                    new CreateBookingCommand(tenantId, new ClientId(crmClientId.Value), new SlotId(newSlotId), detail.Capacity, TenantSuspended: false,
                        BookerIsSlotInstructor: detail.InstructorActorId == actor.Value,
                        SlotStartUtc: detail.StartUtc,
                        // #4343 — the status half of IsBookableAt for the reschedule TARGET slot: a student
                        // must not be able to "move" onto a class that is Cancelled or still a Draft.
                        SlotStatusIsBookingOpen: detail.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen),
                        MembershipId: membershipId),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains(DomainErrorCodes.Booking.ClassIsFull, StringComparison.Ordinal))
        {
            return RescheduleOutcome.NewSlotFull;
        }
        catch (InvalidOperationException)
        {
            return RescheduleOutcome.NewBookingFailed;
        }

        // DEC-070 step 2 / ADR-0017 — a class already paid for must never be offered a second charge. The
        // new booking has a brand-new id, so its subject reference ("booking-<guid>", BookingPaymentOrderId
        // .cs:10) links it to nothing on its own. The order that already holds this student's money is
        // repointed onto that new reference; no money moves and no settlement row is written for the move
        // itself, because none is needed — the new booking reads as paid for the same reason the original
        // did, off the same ledger. #3447 — the new slot's own price/title travel with the repoint, so the
        // order restates what is owed instead of keeping the old class's number; a downward move is
        // recorded as an explicit credit line by the handler, never absorbed. Best-effort by the same
        // reasoning as before: a repoint failure must never turn an otherwise-successful reschedule into a
        // failure, so the worst case stays "pay key wrongly offered", never "reschedule silently didn't
        // happen".
        await RepointOrderToNewBookingAsync(
                sp, tenantId, originalBookingId, created.Id, detail.PriceKopecks ?? 0, detail.Title, cancellationToken)
            .ConfigureAwait(false);

        return RescheduleOutcome.Rescheduled;
    }

    // Step 1 (#3414) carried the payment forward by RECORDING A SECOND SETTLED ROW under the new booking's
    // order id, leaving one student payment visible twice in the tenant money view. With the Order
    // aggregate landed (#3442) there is nothing to carry: the order is what the money is owed against, and
    // a reschedule only changes which booking it stands for. The provider-facing reference on each
    // settlement row is untouched — DEC-070's rejection of re-pointing THAT identifier still holds; the
    // subject list is a different field, internal to Payments and never sent to a provider.
    //
    // The repoint is unconditional on paid-state: an order that is settled, partly settled or owes
    // everything is equally the order for this class, and moving it is what keeps the balance — not the
    // presence of a row under a booking-derived key — the thing that decides the pay key on the new
    // booking.
    private async Task RepointOrderToNewBookingAsync(
        IServiceProvider sp, TenantId tenantId, Guid originalBookingId, Guid newBookingId,
        long newPriceKopecks, string newTitle, CancellationToken cancellationToken)
    {
        try
        {
            // #4638 — no PaymentClientId is passed: the handler bills any credit row under the order's own
            // ClientId, not a fresh one re-derived from the reschedule actor, so a reschedule can never
            // flip an order's payer identity kind mid-lifecycle.
            await sp.GetRequiredService<RepointOrderSubjectHandler>().HandleAsync(
                new RepointOrderSubjectCommand(
                    tenantId,
                    BookingPaymentOrderId.For(originalBookingId),
                    BookingPaymentOrderId.For(newBookingId),
                    newPriceKopecks,
                    newTitle),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Repointing the order from booking {OriginalBookingId} to {NewBookingId} failed; " +
                "the new booking may incorrectly offer a second charge until repointed by hand.",
                originalBookingId, newBookingId);
        }
    }

    private async Task<RescheduleOutcome> CancelOriginalAsync(
        Guid originalSlotId, Guid originalBookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(originalSlotId)), cancellationToken)
            .ConfigureAwait(false);
        // #4952 — a venue-less original has no tenant to cancel a tenant-scoped booking against yet.
        if (detail is null || detail.TenantId is not { } originalTenantIdValue)
            return RescheduleOutcome.OriginalNotReleased;

        try
        {
            await sp.GetRequiredService<CancelBookingHandler>()
                .HandleAsync(
                    new CancelBookingCommand(
                        new TenantId(originalTenantIdValue),
                        new BookingId(originalBookingId),
                        detail.StartUtc,
                        // O-2 (A): reschedule waives the original's cancellation window.
                        CancellationWindow: TimeSpan.Zero,
                        ReasonCode: RescheduleReasonCode),
                    cancellationToken)
                .ConfigureAwait(false);
            return RescheduleOutcome.Rescheduled;
        }
        catch (InvalidOperationException)
        {
            // The new booking already exists; the original could not be released. Honest, not silent.
            return RescheduleOutcome.OriginalNotReleased;
        }
    }

    // The cancellation-reason code stamped on the original when it is released by a reschedule, so the
    // ledger distinguishes a move from an abandonment.
    private const string RescheduleReasonCode = "reschedule";
}
