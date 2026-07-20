using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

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

    public RescheduleClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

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
        var created = await CreateOnNewSlotAsync(newSlotId, actor, email, cancellationToken).ConfigureAwait(false);
        if (created != RescheduleOutcome.Rescheduled)
            return created;

        // 2. New booking exists — release the original in its own scope. O-2 default A: the original's
        //    cancellation window is WAIVED for a reschedule (window = zero), so a move is not blocked by
        //    the same lead-time a plain cancellation enforces; a class that has already STARTED is still
        //    refused (now > start), which surfaces as OriginalNotReleased rather than a silent both-held.
        return await CancelOriginalAsync(originalSlotId, originalBookingId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<RescheduleOutcome> CreateOnNewSlotAsync(
        Guid newSlotId, PlatformActorId actor, string email, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(newSlotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return RescheduleOutcome.NotFound;

        var tenantId = new TenantId(detail.TenantId);
        var crmClientId = await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, actor, email), cancellationToken)
            .ConfigureAwait(false);

        // #3096 — null means pay-per-class, not a failure.
        var membershipId = await sp.GetRequiredService<UsableMembershipLookup>()
            .FindForAsync(tenantId, crmClientId.Value, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            await sp.GetRequiredService<CreateBookingHandler>()
                .HandleAsync(
                    // #3006 — a move onto a class you teach is the same seat as booking it outright.
                    // #3067 — the target slot's own start. Previously bounded only indirectly, by the
                    // caller passing `fromUtc = now` when listing candidates: a window bound, not a guard,
                    // and correct only by accident of that one caller's argument.
                    new CreateBookingCommand(tenantId, new ClientId(crmClientId.Value), new SlotId(newSlotId), detail.Capacity, TenantSuspended: false,
                        BookerIsSlotInstructor: detail.InstructorActorId == actor.Value,
                        SlotStartUtc: detail.StartUtc,
                        MembershipId: membershipId),
                    cancellationToken)
                .ConfigureAwait(false);
            return RescheduleOutcome.Rescheduled;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains(DomainErrorCodes.Booking.ClassIsFull, StringComparison.Ordinal))
        {
            return RescheduleOutcome.NewSlotFull;
        }
        catch (InvalidOperationException)
        {
            return RescheduleOutcome.NewBookingFailed;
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
        if (detail is null)
            return RescheduleOutcome.OriginalNotReleased;

        try
        {
            await sp.GetRequiredService<CancelBookingHandler>()
                .HandleAsync(
                    new CancelBookingCommand(
                        new TenantId(detail.TenantId),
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
