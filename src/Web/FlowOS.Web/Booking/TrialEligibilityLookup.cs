// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

/// #3257 (Feature A #3238) — answers "should THIS booking be a free trial, and does the client already
/// have a prior confirmed booking in the class's discipline".
///
/// <para>Composed in the host because the decision spans three modules that must not reference each other:
/// the studio's trial policy (Payments), the client's confirmed booking history (Booking), and each slot's
/// discipline (Scheduling). <c>Booking.Create</c> takes the two raw facts and re-guards them; this class
/// resolves them, exactly as <see cref="UsableMembershipLookup"/> composes the membership decision (#1904).</para>
///
/// <para>Tenant-scoped by design (Feature A; cross-studio identity is Feature C). Only a PRICED class in a
/// KNOWN discipline under an ENABLED Free-mode policy can be a trial. A returning student in that discipline
/// is not offered one and simply books normally — <c>TrialApplies</c> is false, never an exception; the
/// domain's <c>trial.not_eligible_for_discipline</c> throw is a backstop this caller never trips.</para>
public sealed class TrialEligibilityLookup
{
    private readonly GetTrialClassPolicyQueryHandler _policy;
    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;

    public TrialEligibilityLookup(GetTrialClassPolicyQueryHandler policy, IBookingRepository bookings, IScheduleSlotRepository slots)
    {
        _policy = policy;
        _bookings = bookings;
        _slots = slots;
    }

    public async Task<TrialEligibility> ResolveAsync(
        TenantId tenantId, Guid clientId, string? slotDiscipline, long? slotPriceKopecks, CancellationToken cancellationToken)
    {
        // A trial only means anything on a PRICED class in a KNOWN discipline: a free class is already free,
        // and per-discipline newcomer eligibility is undefined without a discipline.
        if (slotPriceKopecks is not > 0 || string.IsNullOrEmpty(slotDiscipline))
            return TrialEligibility.None;

        var policy = await _policy
            .HandleAsync(new GetTrialClassPolicyQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);
        // #3643 (Feature B) — both modes are honoured now. TenantTrialPolicy's own Validate invariant
        // already guarantees Discounted always carries a positive DiscountedPriceKopecks, so no further
        // null-check is needed here.
        if (!policy.Enabled)
            return TrialEligibility.None;

        var confirmedSlotIds = await _bookings
            .GetConfirmedSlotIdsByClientAsync(tenantId, new ClientId(clientId), cancellationToken)
            .ConfigureAwait(false);

        var hasPrior = false;
        if (confirmedSlotIds.Count > 0)
        {
            var slots = await _slots
                .GetByIdsAsync(tenantId, confirmedSlotIds.Select(s => new ScheduleSlotId(s.Value)).ToList(), cancellationToken)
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
        var discountedPrice = policy.DiscountedPriceKopecks is { } fixedPrice ? Math.Min(fixedPrice, slotPriceKopecks.Value) : (long?)null;
        return new TrialEligibility(
            TrialApplies: trialApplies,
            HasPriorInDiscipline: hasPrior,
            IsDiscounted: trialApplies && policy.Mode == TrialPricingMode.Discounted,
            DiscountedPriceKopecks: trialApplies && policy.Mode == TrialPricingMode.Discounted ? discountedPrice : null);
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
