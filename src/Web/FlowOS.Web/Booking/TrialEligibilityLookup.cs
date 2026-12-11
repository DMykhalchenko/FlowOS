// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Booking;

/// #3257 (Feature A #3238) — answers "should THIS booking be a free trial, and does the client already
/// have a prior confirmed booking in the class's discipline".
///
/// <para>Composed in the host because the decision spans three modules that must not reference each other:
/// the studio's trial policy (Payments), the client's confirmed booking history (Booking) and attended classes (Attendance), and each slot's
/// discipline (Scheduling). <c>Booking.Create</c> takes the two raw facts and re-guards them; this class
/// resolves them (a prior class is a confirmed booking OR an attendance, #9277), exactly as <see cref="UsableMembershipLookup"/> composes the membership decision (#1904).</para>
///
/// <para>Tenant-scoped by design (Feature A; cross-studio identity is Feature C). Only a PRICED class in a
/// KNOWN discipline that offers a first class itself (#7424) or under an ENABLED studio policy can be a trial. A returning student in that discipline
/// is not offered one and simply books normally — <c>TrialApplies</c> is false, never an exception; the
/// domain's <c>trial.not_eligible_for_discipline</c> throw is a backstop this caller never trips.</para>
public sealed class TrialEligibilityLookup
{
    private readonly GetTrialClassPolicyQueryHandler _policy;
    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly GetAttendedSlotIdsBySubjectInTenantQueryHandler _attended;
    private readonly IClientRepository _clients;

    public TrialEligibilityLookup(
        GetTrialClassPolicyQueryHandler policy, IBookingRepository bookings, IScheduleSlotRepository slots,
        GetAttendedSlotIdsBySubjectInTenantQueryHandler attended, IClientRepository clients)
    {
        _policy = policy;
        _bookings = bookings;
        _slots = slots;
        _attended = attended;
        _clients = clients;
    }

    public async Task<TrialEligibility> ResolveAsync(
        TenantId tenantId, Guid clientId, Guid slotId, string? slotDiscipline, long? slotPriceKopecks, string? slotEventType, CancellationToken cancellationToken)
    {
        // #11190 (owner 22.11), corrected by #11986 (owner 02.12) — the trial price is for an ordinary group class, one-off (Class) or recurring (Series:
        // a weekly repeat of the same class, not a course). A Masterclass and an Individual session are always the full price.
        // REQUIRED, no default: a caller that did not say what kind of event it is asking about must not get a trial by silence.
        if (!IsRegularClass(slotEventType))
            return TrialEligibility.None;

        // A trial only means anything on a PRICED class in a KNOWN discipline: a free class is already free,
        // and per-discipline newcomer eligibility is undefined without a discipline.
        if (slotPriceKopecks is not > 0 || string.IsNullOrEmpty(slotDiscipline))
            return TrialEligibility.None;

        // #7424 (DEC-250 D21-K2) — the class's own offer decides when it makes one: Free, or Percent(n) at the class price × (1 − n%).
        // Only a class that offers nothing falls back to the studio's policy (its fixed first-class price). The offer is read off the
        // slot here, never taken from the caller, so every door prices the first class the same way; it is locked after the first
        // booking (D21-K4), so the order handler reads the same value later.
        var slotOffer = await SlotOfferAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        var policy = await _policy
            .HandleAsync(new GetTrialClassPolicyQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);
        // #3643 (Feature B) — both modes are honoured now. TenantTrialPolicy's own Validate invariant
        // already guarantees Discounted always carries a positive DiscountedPriceKopecks, so no further
        // null-check is needed here.
        if (slotOffer.Kind == TrialOfferKind.None && !policy.Enabled)
            return TrialEligibility.None;

        // #8670 / DEC-423 — a LIVE booking holds the right (else several trials could be booked at once); a cancelled one, by the student or with the class, hands it back; attendance spends it. The race of two parallel claims on different slots is accepted (DEC-423).
        // #9277 — a prior class is a CONFIRMED BOOKING or an ATTENDANCE. A student the studio taught in person and
        // took cash from holds the second and never the first (the studio marked her present at the door), so
        // counting bookings alone read her as a newcomer and charged her the first-class price.
        var priorSlotIds = (await _bookings
            .GetConfirmedSlotIdsByClientAsync(tenantId, new Modules.Booking.Domain.ValueObjects.ClientId(clientId), cancellationToken)
            .ConfigureAwait(false))
            .Select(s => s.Value)
            .ToList();
        priorSlotIds.AddRange(await AttendedSlotIdsAsync(tenantId, clientId, cancellationToken).ConfigureAwait(false));

        var hasPrior = false;
        if (priorSlotIds.Count > 0)
        {
            var slots = await _slots
                .GetByIdsAsync(tenantId, priorSlotIds.Distinct().Select(id => new ScheduleSlotId(id)).ToList(), cancellationToken)
                .ConfigureAwait(false);
            hasPrior = slots.Any(s => s.Discipline == slotDiscipline);
        }

        // A newcomer in this discipline is offered the trial; a returning student books normally.
        //
        // #3771 — IsDiscounted/DiscountedPriceKopecks are gated on TrialApplies (!hasPrior), not on the
        // policy's mode alone. policy.Mode == Discounted is a fact about the TENANT; whether THIS viewer
        // may claim a trial at all is TrialApplies. Reporting IsDiscounted from the tenant's mode regardless
        // of eligibility let a RETURNING student's TrialEligibility read IsDiscounted=true with
        // TrialApplies=false — every consumer of this struct (BookingPage's price display, its checkout
        // amount, and the TrialIsDiscounted flag on CreateBookingCommand) then either showed them a price
        // they had no right to or, worse, sent TrialIsDiscounted=true alongside TrialRequested=false, which
        // Booking.Create refuses outright (trial.discounted_flag_without_trial) — the booking failed with no
        // explanation. A returning student is not a trial claim of any mode, discounted or otherwise.
        var trialApplies = !hasPrior;
        // #9042 — a discount never costs more than the full price: the studio's fixed first-class price is
        // capped by THIS class's price, so a class cheaper than that figure is not "discounted" upward.
        var (isDiscounted, discountedPrice) = slotOffer.Kind switch
        {
            TrialOfferKind.Free => (false, (long?)null),
            TrialOfferKind.Percent => (true, slotOffer.PriceFor(slotPriceKopecks.Value)),
            _ => (policy.Mode == TrialPricingMode.Discounted,
                policy.DiscountedPriceKopecks is { } fixedPrice ? Math.Min(fixedPrice, slotPriceKopecks.Value) : (long?)null),
        };
        return new TrialEligibility(
            TrialApplies: trialApplies,
            HasPriorInDiscipline: hasPrior,
            IsDiscounted: trialApplies && isDiscounted,
            DiscountedPriceKopecks: trialApplies && isDiscounted ? discountedPrice : null);
    }

    // A slot that cannot be read (deleted, another tenant's) offers nothing, and the studio's policy answers as before.
    private async Task<TrialOffer> SlotOfferAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(new ScheduleSlotId(slotId), tenantId, cancellationToken).ConfigureAwait(false);
        return slot?.PaymentTerms.Trial() ?? TrialOffer.None;
    }

    // The one reading of «an ordinary group class» for every caller: the lookup above and the fact each booking command reports to the domain.
    public static bool IsRegularClass(string? eventType) =>
        string.Equals(eventType, nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleEventType.Class), StringComparison.Ordinal)
        || string.Equals(eventType, nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleEventType.Series), StringComparison.Ordinal);

    // Attendance records a person under up to TWO subjects: the platform account they are linked to, and DEC-057's
    // tenant-local surrogate keyed by their client id (a walk-in recorded before they had an account, or one who
    // never gets one). Both are asked, one at a time on purpose — every handler in the scope shares one DbContext.
    private async Task<List<Guid>> AttendedSlotIdsAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var attended = new List<Guid>();
        if (clientId == Guid.Empty)
            return attended;

        attended.AddRange(await _attended
            .HandleAsync(new GetAttendedSlotIdsBySubjectInTenantQuery(tenantId, TrustSubjectRef.From(tenantId, new AttendanceClientId(clientId))), cancellationToken)
            .ConfigureAwait(false));

        var client = await _clients.FindAsync(new Modules.CRM.Domain.ValueObjects.ClientId(clientId), tenantId, cancellationToken).ConfigureAwait(false);
        if (client?.LinkedActorId is { } actorId)
        {
            attended.AddRange(await _attended
                .HandleAsync(new GetAttendedSlotIdsBySubjectInTenantQuery(tenantId, TrustSubjectRef.From(actorId)), cancellationToken)
                .ConfigureAwait(false));
        }

        return attended;
    }
}

/// The facts the booking flow needs: whether this booking should be a trial, which billing mode it would
/// be claimed under, and the raw per-discipline history flag <c>Booking.Create</c> re-guards.
///
/// #3643 — <c>DiscountedPriceKopecks</c> is carried here, not re-read from the policy a second time, so a
/// caller that must charge online at booking time (BookingPage's immediate LiqPay checkout) prices the
/// charge off the SAME read that decided the booking is a discounted trial — never off <c>Slot.PriceKopecks</c>,
/// which is the class's full price and would silently overcharge a discounted-trial newcomer the moment the
/// two diverge (the case #3643 exists to introduce).
public readonly record struct TrialEligibility(bool TrialApplies, bool HasPriorInDiscipline, bool IsDiscounted, long? DiscountedPriceKopecks = null)
{
    public static TrialEligibility None { get; } = new(false, false, false, null);
}
