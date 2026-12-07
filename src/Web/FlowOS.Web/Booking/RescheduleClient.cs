// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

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
    // #6223 — the target slot already carries an active booking for this same client (INV-BKG-003,
    // booking.duplicate_active_booking). Distinct from NewBookingFailed because a host-initiated
    // transfer must surface this BY NAME (#6223 AC) rather than as a generic failure; self-service
    // reschedule's own UI still folds it into the same generic message as any other NewBookingFailed
    // case, so splitting it out here changes nothing there.
    AlreadyBooked,
    // D52-X69 (#12188) — the person's answer came after the deadline of the proposal (2 h before the original class): nothing moved.
    ProposalExpired,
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
        CancellationToken cancellationToken);

    // #6223 — the HOST-facing move: a host transfers a PARTICIPANT's booking, not their own. Unlike
    // RescheduleAsync, the destination CRM client is not derived from any acting actor at all — it is
    // the original booking's own ClientId, passed straight through. Reusing RescheduleAsync unchanged
    // would silently attach the new booking to the HOST's own CRM record instead of the participant's
    // (see the issue's "Resolved design direction"). Works for linked and phone-only/unlinked
    // participants alike, because an existing ClientId needs no PlatformActorId to resolve.
    Task<RescheduleOutcome> TransferAsync(
        Guid originalSlotId,
        Guid originalBookingId,
        Guid newSlotId,
        Guid clientId,
        CancellationToken cancellationToken);

    // #6223 — per-participant BEST-EFFORT (owner ruling): whoever fits moves; a participant whose target
    // has since filled keeps their original booking and is surfaced individually. No batch rollback — the
    // existing single-transfer RescheduleOutcome is simply applied once per participant, in a loop, here.
    Task<IReadOnlyDictionary<Guid, RescheduleOutcome>> TransferParticipantsAsync(
        Guid originalSlotId,
        Guid newSlotId,
        IReadOnlyList<(Guid BookingId, Guid ClientId)> participants,
        CancellationToken cancellationToken);

    // D52-X69 (#12188) — the person's «Погодитись» to a space's proposal to move them: the held seat is confirmed, the order moves onto it, and the original booking
    // is released. A default that throws, like the repository's: only the real client answers a proposal.
    Task<RescheduleOutcome> AcceptTransferProposalAsync(PlatformActorId answerActor, Guid proposalId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    // «Залишити як є» (the person) and «Скасувати пропозицію» (the host who proposed): the held seat is freed and the booking stays as it was. Rescheduled means the proposal
    // was ended; NotFound is a proposal of someone else's or none; ProposalExpired is one that was already answered or has lapsed (a second press, a stale tab).
    Task<RescheduleOutcome> DeclineTransferProposalAsync(PlatformActorId answerActor, Guid proposalId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<RescheduleOutcome> WithdrawTransferProposalAsync(PlatformActorId hostActor, Guid proposalId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    // D52-X69 (#12188; board EventMoveStudent) — «Запропонувати»: the space offers a booked person with an account a seat in another class and holds it until they answer.
    // Rescheduled = proposed; NewSlotFull, AlreadyBooked (already on the new class or already proposed), ProposalExpired (less than two hours to the original class) and NotFound say why not.
    // The money and the original booking are not touched here: they follow the person's «Погодитись».
    Task<RescheduleOutcome> ProposeTransferAsync(PlatformActorId hostActor, PlatformActorId answerActor, Guid originalBookingId, Guid newSlotId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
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
        CancellationToken cancellationToken)
    {
        // 1. New booking first — its own scope. A full new slot leaves the original untouched (waitlist),
        //    any other failure leaves the original intact (recovery). Self-service: the destination CRM
        //    client is derived from the ACTOR doing the moving (they are moving their own booking).
        var created = await CreateOnNewSlotForActorAsync(originalBookingId, newSlotId, actor, cancellationToken).ConfigureAwait(false);
        if (created != RescheduleOutcome.Rescheduled)
            return created;

        // 2. New booking exists — release the original in its own scope. O-2 default A: the original's
        //    cancellation window is WAIVED for a reschedule (window = zero), so a move is not blocked by
        //    the same lead-time a plain cancellation enforces; a class that has already STARTED is still
        //    refused (now > start), which surfaces as OriginalNotReleased rather than a silent both-held.
        return await CancelOriginalAsync(originalSlotId, originalBookingId, RescheduleReasonCode, cancellationToken).ConfigureAwait(false);
    }

    public async Task<RescheduleOutcome> TransferAsync(
        Guid originalSlotId, Guid originalBookingId, Guid newSlotId, Guid clientId, CancellationToken cancellationToken)
    {
        // Same new-booking-first ordering as RescheduleAsync above — only WHO the new booking is for
        // differs: the original booking's own ClientId, never derived from the host's own actor id.
        // #3006's "booking onto a class you teach" exemption is deliberately NOT resolved here: it would
        // need a client→actor lookup this path has no other use for, and a host transferring a booking
        // for a person who also happens to instruct the TARGET class is not a shape #6223 was asked to
        // cover — that person would move themselves via the self-service RescheduleAsync path instead.
        var created = await CreateOnNewSlotForClientAsync(
                originalBookingId, newSlotId, clientId, bookerIsSlotInstructor: false, cancellationToken)
            .ConfigureAwait(false);
        if (created != RescheduleOutcome.Rescheduled)
            return created;

        // Same window waiver as self-service — a host-initiated move must not be blocked by the lead-time
        // a voluntary cancellation enforces. Reason code distinguishes a HOST move from a self-service one
        // on the ledger (#6223's own "Events Affected" recommendation).
        return await CancelOriginalAsync(originalSlotId, originalBookingId, HostTransferReasonCode, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, RescheduleOutcome>> TransferParticipantsAsync(
        Guid originalSlotId, Guid newSlotId, IReadOnlyList<(Guid BookingId, Guid ClientId)> participants,
        CancellationToken cancellationToken)
    {
        // Best-effort, no batch transaction (owner ruling, #6223): each participant's own TransferAsync
        // call already carries the new-booking-first guarantee for THAT participant; one participant's
        // NewSlotFull must not stop the next from moving, so failures are collected, never thrown.
        var results = new Dictionary<Guid, RescheduleOutcome>();
        foreach (var (bookingId, clientId) in participants)
        {
            results[bookingId] = await TransferAsync(originalSlotId, bookingId, newSlotId, clientId, cancellationToken)
                .ConfigureAwait(false);
        }

        return results;
    }

    // The held seat is confirmed FIRST (its own scope and transaction) — a full or lapsed proposal leaves the original untouched; only then the order moves and the original
    // is released, in the same order as a move the person makes themselves. The new booking already carries the original's membership, trial and arrival (Booking.AcceptTransferProposal).
    public async Task<RescheduleOutcome> AcceptTransferProposalAsync(PlatformActorId answerActor, Guid proposalId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var bookings = sp.GetRequiredService<IBookingRepository>();

        var proposal = await bookings.FindTransferProposalAsync(new BookingId(proposalId), cancellationToken).ConfigureAwait(false);
        if (proposal is null || proposal.TransferAnswerActorId != answerActor.Value)
            return RescheduleOutcome.NotFound;

        var original = (await bookings.GetByIdsAsync([new BookingId(proposal.TransferFromBookingId!.Value)], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(proposal.SlotId.Value)), cancellationToken)
            .ConfigureAwait(false);
        if (original is null || detail is null)
            return RescheduleOutcome.NotFound;

        try
        {
            await sp.GetRequiredService<AcceptBookingTransferHandler>().HandleAsync(
                new AcceptBookingTransferCommand(answerActor, proposal.Id, detail.Capacity, FlowOS.Web.Booking.AttendanceModeDefaults.Parse(detail.Format)),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains(DomainErrorCodes.Booking.ClassIsFull, StringComparison.Ordinal))
        {
            return RescheduleOutcome.NewSlotFull;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("booking.transfer_expired", StringComparison.Ordinal))
        {
            return RescheduleOutcome.ProposalExpired;
        }
        catch (InvalidOperationException)
        {
            return RescheduleOutcome.NewBookingFailed;
        }

        // A booking made as the person's own actor on no studio has no order to move (the same line RescheduleAsync draws for a venue-less class).
        if (original.TenantIdOrNull is { } tenantId)
        {
            long? priorListPriceKopecks = null;
            if (original.IsTrial)
            {
                var originalSlot = await sp.GetRequiredService<GetEventDetailHandler>()
                    .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(original.SlotId.Value)), cancellationToken)
                    .ConfigureAwait(false);
                priorListPriceKopecks = originalSlot?.PriceKopecks ?? detail.PriceKopecks ?? 0;
            }

            await RepointOrderToNewBookingAsync(sp, tenantId, original.Id.Value, proposal.Id.Value, detail.PriceKopecks ?? 0, detail.Title, priorListPriceKopecks, cancellationToken, returnDifference: true)
                .ConfigureAwait(false);
        }

        return await CancelOriginalAsync(original.SlotId.Value, original.Id.Value, HostTransferReasonCode, cancellationToken).ConfigureAwait(false);
    }

    public async Task<RescheduleOutcome> ProposeTransferAsync(PlatformActorId hostActor, PlatformActorId answerActor, Guid originalBookingId, Guid newSlotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var original = (await sp.GetRequiredService<IBookingRepository>().GetByIdsAsync([new BookingId(originalBookingId)], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var details = sp.GetRequiredService<GetEventDetailHandler>();
        var from = original is null ? null : await details.HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(original.SlotId.Value)), cancellationToken).ConfigureAwait(false);
        var to = await details.HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(newSlotId)), cancellationToken).ConfigureAwait(false);
        if (original is null || from is null || to is null || to.TenantId is not { } toTenant || from.TenantId != to.TenantId)
            return RescheduleOutcome.NotFound;

        try
        {
            await sp.GetRequiredService<ProposeBookingTransferHandler>().HandleAsync(
                new ProposeBookingTransferCommand(
                    hostActor, answerActor, original.Id, from.StartUtc, new TenantId(toTenant), new SlotId(newSlotId), to.Capacity,
                    AnswerIsNewSlotInstructor: to.InstructorActorId == answerActor.Value,
                    NewSlotStatusIsBookingOpen: to.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen),
                    NewSlotStartUtc: to.StartUtc,
                    NewSlotFormat: FlowOS.Web.Booking.AttendanceModeDefaults.Parse(to.Format)),
                cancellationToken).ConfigureAwait(false);
            return RescheduleOutcome.Rescheduled;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains(DomainErrorCodes.Booking.ClassIsFull, StringComparison.Ordinal))
        {
            return RescheduleOutcome.NewSlotFull;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("booking.duplicate_active_booking", StringComparison.Ordinal)
            || ex.Message.Contains("booking.transfer_already_proposed", StringComparison.Ordinal))
        {
            return RescheduleOutcome.AlreadyBooked;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("booking.transfer_too_late", StringComparison.Ordinal))
        {
            return RescheduleOutcome.ProposalExpired;
        }
        catch (InvalidOperationException)
        {
            return RescheduleOutcome.NewBookingFailed;
        }
    }

    public Task<RescheduleOutcome> DeclineTransferProposalAsync(PlatformActorId answerActor, Guid proposalId, CancellationToken cancellationToken) =>
        EndTransferProposalAsync(
            proposalId,
            (sp, id) => sp.GetRequiredService<DeclineBookingTransferHandler>().HandleAsync(new DeclineBookingTransferCommand(answerActor, id), cancellationToken));

    public Task<RescheduleOutcome> WithdrawTransferProposalAsync(PlatformActorId hostActor, Guid proposalId, CancellationToken cancellationToken) =>
        EndTransferProposalAsync(
            proposalId,
            (sp, id) => sp.GetRequiredService<WithdrawBookingTransferHandler>().HandleAsync(new WithdrawBookingTransferCommand(hostActor, id), cancellationToken));

    private async Task<RescheduleOutcome> EndTransferProposalAsync(Guid proposalId, Func<IServiceProvider, BookingId, Task> end)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            await end(scope.ServiceProvider, new BookingId(proposalId)).ConfigureAwait(false);
            return RescheduleOutcome.Rescheduled;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("booking.transfer_not_found", StringComparison.Ordinal))
        {
            return RescheduleOutcome.NotFound;
        }
        // Already answered, withdrawn or lapsed: the same end state the person or the host asked for, reported as what it is.
        catch (InvalidOperationException ex) when (ex.Message.Contains("booking.invalid_transition", StringComparison.Ordinal))
        {
            return RescheduleOutcome.ProposalExpired;
        }
    }

    // Self-service: resolve (or create) the CRM client from the ACTOR who is moving their own booking.
    private async Task<RescheduleOutcome> CreateOnNewSlotForActorAsync(
        Guid originalBookingId, Guid newSlotId, PlatformActorId actor, CancellationToken cancellationToken)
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

        // #7480 — a practitioner's class in this studio's hall is not the studio's to book into: moving onto it would mint the studio a CRM
        // client and a booking the studio does not own. Treated like the venue-less target above until a move between owners is built.
        if (sp.GetRequiredService<ActorSlotBooker>().IsActorRouteInHall(detail.Owner, detail.TenantId, detail.Confidential))
            return RescheduleOutcome.NotFound;

        // #11737 — and the other way round: a booking made as the person's own actor (a class in a rented hall) is not moved onto a studio's class, which would mint the
        // studio a client for it and cancel the practitioner's booking.
        var ownByActor = await sp.GetRequiredService<IBookingRepository>().FindByActorSubjectAsync(actor, cancellationToken).ConfigureAwait(false);
        if (ownByActor.Any(b => b.Id.Value == originalBookingId))
            return RescheduleOutcome.NotFound;

        var tenantId = new TenantId(newTenantIdValue);
        var crmClientId = await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(
                await sp.GetRequiredService<ILinkedClientCommandLookup>().ForAsync(tenantId, actor, ClientOrigin.Booking, cancellationToken).ConfigureAwait(false),
                cancellationToken)
            .ConfigureAwait(false);

        return await CreateBookingOnResolvedSlotAsync(
                sp, tenantId, detail, originalBookingId, newSlotId, crmClientId.Value,
                bookerIsSlotInstructor: detail.InstructorActorId == actor.Value, hostMoves: false, cancellationToken)
            .ConfigureAwait(false);
    }

    // #6223 — host-facing core: the destination CRM client is GIVEN, never derived from an actor. This is
    // what makes the transfer correct for every participant (linked or phone-only/unlinked alike) — an
    // existing ClientId needs no PlatformActorId to resolve, so there is nothing to fail over for the
    // unlinked case the way an actor-derived lookup would have to.
    private async Task<RescheduleOutcome> CreateOnNewSlotForClientAsync(
        Guid originalBookingId, Guid newSlotId, Guid clientId, bool bookerIsSlotInstructor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(newSlotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null || detail.TenantId is not { } newTenantIdValue)
            return RescheduleOutcome.NotFound;

        // #7480 — see the self-service path above: the given studio Client has no booking to receive on a practitioner's hall class.
        if (sp.GetRequiredService<ActorSlotBooker>().IsActorRouteInHall(detail.Owner, detail.TenantId, detail.Confidential))
            return RescheduleOutcome.NotFound;

        var tenantId = new TenantId(newTenantIdValue);

        return await CreateBookingOnResolvedSlotAsync(
                sp, tenantId, detail, originalBookingId, newSlotId, clientId, bookerIsSlotInstructor, hostMoves: true, cancellationToken)
            .ConfigureAwait(false);
    }

    // The half both paths above share once a destination CRM client is in hand: membership lookup,
    // CreateBookingCommand, the capacity/duplicate-booking branches, and the order repoint.
    private async Task<RescheduleOutcome> CreateBookingOnResolvedSlotAsync(
        IServiceProvider sp, TenantId tenantId, EventDetailDto detail, Guid originalBookingId, Guid newSlotId,
        Guid crmClientId, bool bookerIsSlotInstructor, bool hostMoves, CancellationToken cancellationToken)
    {
        // #3096 — null means pay-per-class, not a failure.
        var membershipId = await sp.GetRequiredService<UsableMembershipLookup>()
            .FindForAsync(tenantId, crmClientId, newSlotId, cancellationToken)
            .ConfigureAwait(false);

        // #9044 — a move is the same booking at another time, so a trial stays the trial it was: «перше заняття» is not spent twice and its price does not
        // become the class's list price. Only the facts of the booking being moved are read; whether a NEWCOMER may claim a trial is not asked again.
        var original = await sp.GetRequiredService<IBookingRepository>()
            .FindAsync(new BookingId(originalBookingId), tenantId, cancellationToken)
            .ConfigureAwait(false);
        var movesATrial = original is { IsTrial: true };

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
                    new CreateBookingCommand(tenantId, new ClientId(crmClientId), new SlotId(newSlotId), detail.Capacity, TenantSuspended: false,
                        BookerIsSlotInstructor: bookerIsSlotInstructor,
                        SlotStartUtc: detail.StartUtc,
                        // #4343 — the status half of IsBookableAt for the reschedule TARGET slot: a student
                        // must not be able to "move" onto a class that is Cancelled or still a Draft.
                        SlotStatusIsBookingOpen: detail.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.BookingOpen),
                        SlotIsConfidential: detail.Confidential,
                        MembershipId: membershipId,
                        TrialRequested: movesATrial,
                        SlotIsRegularClass: TrialEligibilityLookup.IsRegularClass(detail.EventType),
                        TrialIsDiscounted: original is { IsDiscountedTrial: true },
                        // #11965 — a move keeps where the person came from and the door they booked through, so the host's «звідки» (#7635) and the
                        // analytics read the same arrival on the new class as on the old one.
                        Attribution: original?.Attribution,
                        BookedThrough: original?.BookedThrough,
                        // ...and marks the new booking as the replacement, so the first-touch counts do not take it for a second arrival.
                        RescheduledFromBookingId: originalBookingId,
                        SlotFormat: FlowOS.Web.Booking.AttendanceModeDefaults.Parse(detail.Format),
                        AttendanceMode: FlowOS.Web.Booking.AttendanceModeDefaults.For(FlowOS.Web.Booking.AttendanceModeDefaults.Parse(detail.Format))),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains(DomainErrorCodes.Booking.ClassIsFull, StringComparison.Ordinal))
        {
            return RescheduleOutcome.NewSlotFull;
        }
        // #6223 — INV-BKG-003: this client already holds an active booking on the target slot. Checked
        // BEFORE the generic catch below, and distinct from it, so a host transfer can name the refusal
        // rather than fold it into a generic failure.
        catch (InvalidOperationException ex) when (ex.Message.Contains(DomainErrorCodes.Booking.DuplicateActiveBooking, StringComparison.Ordinal))
        {
            return RescheduleOutcome.AlreadyBooked;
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
        // #9044 — a trial's order moves by the difference of the two list prices, so the same price owes the same amount.
        long? priorListPriceKopecks = null;
        if (movesATrial)
        {
            var originalSlot = await sp.GetRequiredService<GetEventDetailHandler>()
                .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(original!.SlotId.Value)), cancellationToken)
                .ConfigureAwait(false);
            // A slot that cannot be read (or has no price) says nothing about what the trial was sold against, so the move is taken as one between classes of the SAME price: the order keeps
            // its amount. Reading it as 0 would add the whole new list price on top of the discounted amount.
            priorListPriceKopecks = originalSlot?.PriceKopecks ?? detail.PriceKopecks ?? 0;
        }

        // #12298 / D52-X69 item 4 — the difference of a cheaper class goes back the way it was paid: always on a host's move, and on a person's own move made while the
        // class could still be cancelled free. A later own move keeps the credit line, so a move cannot get round «cancelled late, nothing back».
        var returnDifference = hostMoves
            || (original is not null && await IsStillFreeToCancelAsync(sp, original.SlotId.Value, cancellationToken).ConfigureAwait(false));

        await RepointOrderToNewBookingAsync(
                sp, tenantId, originalBookingId, created.Id, detail.PriceKopecks ?? 0, detail.Title, priorListPriceKopecks, cancellationToken, returnDifference)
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
        long newPriceKopecks, string newTitle, long? priorListPriceKopecks, CancellationToken cancellationToken, bool returnDifference = false)
    {
        try
        {
            // #4638 — no PaymentClientId is passed: the handler bills any credit row under the order's own
            // ClientId, not a fresh one re-derived from the reschedule actor, so a reschedule can never
            // flip an order's payer identity kind mid-lifecycle.
            var owed = await sp.GetRequiredService<RepointOrderSubjectHandler>().HandleAsync(
                new RepointOrderSubjectCommand(
                    tenantId,
                    BookingPaymentOrderId.For(originalBookingId),
                    BookingPaymentOrderId.For(newBookingId),
                    newPriceKopecks,
                    newTitle,
                    priorListPriceKopecks,
                    returnDifference),
                cancellationToken).ConfigureAwait(false);

            // D52-X69a — the card refund starts the moment the person agrees. A refusal or no answer from the provider leaves the row owed (its «Повернути» row stays); an
            // on-site payment is never started here: it stays owed to whoever received the money.
            foreach (var row in owed.Where(o => o.PaidOnline))
            {
                await StartDifferenceRefundAsync(sp, tenantId, row, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Repointing the order from booking {OriginalBookingId} to {NewBookingId} failed; " +
                "the new booking may incorrectly offer a second charge until repointed by hand.",
                originalBookingId, newBookingId);
        }
    }

    private async Task StartDifferenceRefundAsync(IServiceProvider sp, TenantId tenantId, TransferDifferenceOwed row, CancellationToken cancellationToken)
    {
        try
        {
            // The way it was paid, whatever the studio's «Куди повертаємо» says: a card charge goes back to the card, never recorded as returned in cash.
            await sp.GetRequiredService<SettleRefundHandler>().HandleAsync(
                new SettleRefundCommand(tenantId, row.Payee, row.PaymentId, row.OwedKopecks, RefundOwedReason.TransferDifference),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "The card refund of {OwedKopecks} kopecks for the moved booking could not be started on payment {PaymentId}; it stays owed.", row.OwedKopecks, row.PaymentId.Value);
        }
    }

    // The class being left, read with its OWNER's window: the practitioner's own for a practitioner's class, the studio's otherwise. A class that cannot be read is
    // treated as late — the money then stays recorded as a credit instead of being sent on a guess.
    private static async Task<bool> IsStillFreeToCancelAsync(IServiceProvider sp, Guid originalSlotId, CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(originalSlotId)), cancellationToken)
            .ConfigureAwait(false);
        if (slot?.TenantId is not { } tenantIdValue)
            return false;

        int? practitionerHours = null;
        int? studioHours = null;
        if (slot.Owner.Kind == SlotOwnerKind.Practitioner)
        {
            var profile = await sp.GetRequiredService<IPractitionerProfileRepository>()
                .FindByActorAsync(new PlatformActorId(slot.Owner.Id), cancellationToken)
                .ConfigureAwait(false);
            practitionerHours = profile?.CancellationWindowHours;
        }
        else
        {
            studioHours = await sp.GetRequiredService<ITenantStatusQuery>()
                .GetCancellationWindowHoursAsync(new TenantId(tenantIdValue), cancellationToken)
                .ConfigureAwait(false);
        }

        var window = SlotOwnerCancellationWindow.Resolve(slot.Owner.Kind, practitionerHours, studioHours);
        return sp.GetRequiredService<TimeProvider>().GetUtcNow() <= slot.StartUtc - window;
    }

    private async Task<RescheduleOutcome> CancelOriginalAsync(
        Guid originalSlotId, Guid originalBookingId, string reasonCode, CancellationToken cancellationToken)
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
                        // O-2 (A): reschedule waives the original's cancellation window — the same waiver
                        // applies to a host-initiated transfer (#6223), for the same reason: a move is not
                        // a voluntary cancellation the lead-time rule was written to discourage.
                        CancellationWindow: TimeSpan.Zero,
                        ReasonCode: reasonCode),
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

    // #6223 — a HOST-initiated move gets its own code, distinct from the student's own self-service
    // "reschedule", so the ledger can tell the two apart (the issue's own "Events Affected"
    // recommendation). BookingHostCancellationNotificationHandler already treats any unrecognised
    // non-lapse code as "a person decided to leave" (its own documented default), so this needs no
    // change there — it degrades correctly without being named in its LapseReasonCodes set.
    private const string HostTransferReasonCode = "host_transfer";
}
