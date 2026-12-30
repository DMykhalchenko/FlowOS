// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingStatus = FlowOS.Modules.Booking.Domain.Entities.BookingStatus;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3478 / ADR-0017 — an order is what is OWED, so it must exist from the moment the obligation arises:
/// the confirmation of a booking on a priced class. Until this handler, every call to
/// <c>OrderProvisioner.EnsureAsync</c> came from a payment-initiating command (LiqPay checkout, monobank
/// invoice, POS charge, offline receipt, comp), so a booking nobody had tried to pay for had NO ORDER AT
/// ALL — the debt existed only as an inference from three separate facts, and no money view could name it.
/// </summary>
/// <remarks>
/// It lives in the Web layer because Web is the composition root: Payments must not reference Scheduling
/// or CRM, and this handler needs both — the slot for the price, the client for the identity Payments
/// bills. The same reason the three existing outbox consumers live here (#1904).
/// </remarks>
public sealed class OrderOnBookingConfirmedHandler : IOutboxEventHandler
{
    private readonly IOrderRepository _orders;
    private readonly OrderProvisioner _provisioner;
    private readonly CouponOrderProvisioner _couponProvisioner;
    private readonly IScheduleSlotRepository _slots;
    private readonly IPaymentPayerResolver _payerResolver;
    private readonly ITenantTrialPolicyRepository _trialPolicies;
    private readonly ITenantPaymentPolicyRepository _paymentPolicies;
    private readonly IPractitionerPaymentPolicyRepository _practitionerPolicies;
    private readonly IClientRepository _clients;
    private readonly IBookingRepository _bookings;
    private readonly IPaymentRepository _payments;
    private readonly ILogger<OrderOnBookingConfirmedHandler> _logger;

    public OrderOnBookingConfirmedHandler(
        IOrderRepository orders,
        OrderProvisioner provisioner,
        CouponOrderProvisioner couponProvisioner,
        IScheduleSlotRepository slots,
        IPaymentPayerResolver payerResolver,
        ITenantTrialPolicyRepository trialPolicies,
        ITenantPaymentPolicyRepository paymentPolicies,
        IPractitionerPaymentPolicyRepository practitionerPolicies,
        IClientRepository clients,
        IBookingRepository bookings,
        IPaymentRepository payments,
        ILogger<OrderOnBookingConfirmedHandler> logger)
    {
        _orders = orders;
        _provisioner = provisioner;
        _couponProvisioner = couponProvisioner;
        _slots = slots;
        _payerResolver = payerResolver;
        _trialPolicies = trialPolicies;
        _paymentPolicies = paymentPolicies;
        _practitionerPolicies = practitionerPolicies;
        _clients = clients;
        _bookings = bookings;
        _payments = payments;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingConfirmedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_confirmed_unreadable");

        // #5255 / DEC-119 — a venue-less booking (BookingSubject of a PlatformActorId) serializes both
        // TenantId and ClientId as JSON null, so this payload's own fields are nullable and are CHECKED
        // rather than dereferenced. There is no studio to bill and no CRM client to bill, so there is
        // nothing to provision: Payments stays tenant-required (DEC-107) and this handler returns,
        // leaving the message handled. Throwing instead — which is what dereferencing did — poisoned the
        // message for every OTHER subscriber of BookingConfirmed too, because OutboxDrainer wraps all of
        // one message's subscribers in a single try/catch.
        //
        // #7480 — a practitioner's class in a studio's hall is neither: the booking carries the hall's tenant AND the student's own
        // actor, with no studio Client. It owes the class price to the slot's owner exactly as a studio Client booking of that slot
        // always did (the payee is read from the slot below), the payer is the student's actor, and the order names nobody.
        var rentedActor = payload.TenantId is not null && payload.Subject is { Kind: BookingSubjectKind.PlatformActor };
        if (payload.TenantId is null || (payload.ClientId is null && !rentedActor))
        {
            _logger.LogInformation(
                "Booking {BookingId} was confirmed without a studio — no order is owed, nothing provisioned.",
                payload.BookingId.Value);
            return;
        }

        var tenantId = new TenantId(payload.TenantId.Value);

        // #3656 — a membership visit, a trial, an unpriced class and a deleted slot all owe ZERO, not
        // NOTHING. Early-returning here (the previous shape) left no order row at all under this booking's
        // subject ref, and OrderProvisioner.EnsureAsync cannot tell "never touched" from "deliberately not
        // owed" — any later caller (GenerateLiqPayCheckoutHandler, a monobank invoice, a POS charge) would
        // provision a brand-new order at whatever price IT was given, inventing a debt the student does not
        // owe. A zero-amount order with no settlements already reads IsSettled == true (Order.cs), so
        // provisioning one here — the same tombstone RecordCompCommand uses for a comp — closes that gap at
        // the domain level: any later provision attempt finds the existing order and every settled-check
        // refuses it, with Payments never needing to see MembershipId or IsTrial itself.
        //
        // #3643 (Feature B) — IsTrial alone is no longer "owes nothing": a Discounted-mode trial claim also
        // sets IsTrial (needed so the once-per-newcomer/discipline guards keep applying to it), so billing
        // must ask the DISTINCT IsDiscountedTrial signal, never IsTrial itself, for what a trial claim owes.
        var amountDueKopecks = 0L;
        var description = "Booking";

        // #4544 — WHO the order is owed to, fixed here with the amount and for the same reason: this is
        // the moment the obligation comes into being, and re-deriving the party later from a slot that
        // may have been edited or deleted would let a charge and its refund resolve differently
        // (DEC-094 rule 1). A slot that cannot be read falls back to the studio — the pre-hoteling rule
        // and what every existing slot means anyway.
        var slotForOwner = await _slots
            .FindAsync(new ScheduleSlotId(payload.SlotId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);
        var payee = slotForOwner?.Owner.ToPayee() ?? ConnectionOwner.Studio(tenantId);

        // #12666 — a booking made on the teacher's own abonement owes nothing either: the visit is drawn from that abonement at the seal.
        var coveredByMembership = payload.MembershipId is not null || payload.TeacherMembershipId is not null;

        if (!coveredByMembership && !payload.IsTrial)
        {
            var slot = slotForOwner;

            // The price is read HERE, at confirmation, and fixed on the order. A later edit to the class
            // price must not silently restate what someone already owes — OrderProvisioner returns an
            // existing order as it stands for exactly that reason. No slot (deleted between confirm and
            // drain) or no price falls through as the zero-debt default above.
            if (slot?.PriceKopecks is { } priceKopecks && priceKopecks > 0)
            {
                amountDueKopecks = priceKopecks;
                description = slot.Title;
            }
        }
        // #9902 — a membership covers the visit even when the same booking also claimed a discounted trial (a signed-in door resolves the membership and the
        // trial independently), so only a booking with NO membership may owe the discounted price; with one, the zero-debt default above stands.
        else if (!coveredByMembership && payload.IsTrial && payload.IsDiscountedTrial)
        {
            // The discounted price is read HERE, fresh, at confirmation — never carried on the event —
            // exactly as the non-trial branch above reads the slot's price at confirmation rather than
            // trusting a number baked in earlier. If the studio disabled or repriced the policy between the
            // claim and this drain, this falls through to the zero-debt default rather than inventing an
            // amount: an outbox handler must never throw over a policy edit race, only over unreadable data.
            //
            // #7424 (DEC-250 D21-K2) — a class that offers its own first class at a percent off is priced by that offer, the same
            // precedence TrialEligibilityLookup showed the student: the class price × (1 − n%), to the kopeck. The offer is locked after
            // the first booking (D21-K4), so this read cannot see a different percent from the one the booking was made at.
            var slotOffer = slotForOwner?.PaymentTerms.Trial() ?? TrialOffer.None;
            var policy = slotOffer.Kind == TrialOfferKind.None
                ? await _trialPolicies.FindByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false)
                : null;
            if (slotOffer.Kind == TrialOfferKind.Percent && slotForOwner?.PriceKopecks is { } offeredClassPrice and > 0)
            {
                amountDueKopecks = slotOffer.PriceFor(offeredClassPrice);
                description = "Trial class (discounted)";
            }
            else if (policy is { Enabled: true, Mode: TrialPricingMode.Discounted, DiscountedPriceKopecks: { } discountedPriceKopecks } && discountedPriceKopecks > 0)
            {
                // #9042 — a discount never costs more than the class itself: the studio's fixed first-class price is
                // capped by the price read off the slot, the same cap the booking page showed.
                amountDueKopecks = slotForOwner?.PriceKopecks is { } classPrice and > 0 ? Math.Min(discountedPriceKopecks, classPrice) : discountedPriceKopecks;
                description = "Trial class (discounted)";
            }
        }

        var payer = rentedActor
            ? await _payerResolver.ResolveFromActorAsync(tenantId, new PlatformActorId(payload.Subject!.Id), cancellationToken).ConfigureAwait(false)
            : await _payerResolver.ResolveFromCrmClientAsync(tenantId, payload.ClientId!.Value, cancellationToken).ConfigureAwait(false);

        // #5739 — the same FirstName/LastName join EventDetailClient's own checkout path uses (#5389), so
        // an order provisioned here reads the same name a later settlement attempt would have carried. A
        // client the CRM has no record of (deleted between confirmation and drain) simply leaves the order
        // with no name of its own, matching what GetOutstandingOrdersInWindowQuery already treated as "no
        // settlement row yet" for a wholly unsettled order.
        var client = rentedActor
            ? null
            : await _clients.FindAsync(new ClientId(payload.ClientId!.Value), tenantId, cancellationToken).ConfigureAwait(false);
        var clientDisplayName = client is null ? null : $"{client.FirstName} {client.LastName}".Trim();

        // #7323 — the «Оплатіть до» deadline (OrderPayBy has the rule). Read here for the reason the price is: this
        // is the moment the obligation arises, and the class start and the policy are both known. A slot that
        // cannot be read leaves no deadline rather than an invented one.
        DateTimeOffset? payByUtc = null;
        var now = DateTimeOffset.UtcNow;
        // #11745 — a class a teacher owns takes HER timing first (the reader of this rule is the one that tells the student when to pay, as the booking page and the seat release are).
        // The hall's timing then applies to a studio-client booking of her slot; a booking by the student's own actor, which the studio does not sell (design note §9 Q3), has a deadline only from the teacher's own word.
        if (amountDueKopecks > 0 && slotForOwner?.TimeRange is { } classRange)
        {
            PaymentTimingPolicy? timing = slotForOwner.Owner.Kind == SlotOwnerKind.Practitioner
                ? (await _practitionerPolicies.FindByActorAsync(new PlatformActorId(slotForOwner.Owner.Id), cancellationToken).ConfigureAwait(false))?.TimingPolicy
                : null;
            if (timing is null && !rentedActor)
                timing = (await _paymentPolicies.FindByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))?.TimingPolicy ?? PaymentTimingPolicy.Off;

            if (timing is { } effective)
                payByUtc = OrderPayBy.For(effective, amountDueKopecks, classRange.StartUtc, now, slotForOwner.MinBookings?.CheckAtUtc(classRange.StartUtc));
        }

        // Idempotent under at-least-once delivery: EnsureAsync keys on the subject reference and returns
        // the existing order untouched, so a replay writes nothing rather than a second debt.
        // #9172 — EnsureAsync takes the subject lock and the save commits it; a drain batch shares this scope across messages, so a
        // failure in between must release it here rather than leave the next handlers' writes inside its transaction.
        var subjectRef = BookingPaymentOrderId.For(payload.BookingId.Value);
        long owedKopecks;
        try
        {
            // #8074 (DEC-455) — a coupon takes its percent off a class the STUDIO sells at its own price: not a trial, not a visit of a membership,
            // not a class a practitioner is paid for.
            var takesACoupon = amountDueKopecks > 0 && !payload.IsTrial && !rentedActor && payee.Kind == ConnectionOwnerKind.Studio;
            var order = takesACoupon
                ? await _couponProvisioner.EnsureAsync(
                    tenantId, payload.ClientId!.Value, payer, subjectRef, amountDueKopecks, description, clientDisplayName, payByUtc, cancellationToken).ConfigureAwait(false)
                : await _provisioner.EnsureAsync(
                    tenantId,
                    payee,
                    payer,
                    subjectRef,
                    amountDueKopecks,
                    description,
                    cancellationToken,
                    clientDisplayName,
                    payByUtc).ConfigureAwait(false);

            // #12371 — the cancellation may already have been handled, finding no order.
            var booking = await _bookings.FindAsync(new BookingId(payload.BookingId.Value), tenantId, cancellationToken).ConfigureAwait(false);
            if (booking is { Status: BookingStatus.Cancelled })
                await DebtOfCancelledSubject.VoidIfNothingSettledAsync(order, subjectRef, _payments, "booking.cancelled", now, cancellationToken).ConfigureAwait(false);

            await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            owedKopecks = order.AmountDueKopecks;
        }
        catch
        {
            await _orders.AbandonUnitOfWorkAsync().ConfigureAwait(false);
            throw;
        }

        _logger.LogInformation(
            "Order provisioned for confirmed booking {BookingId} on slot {SlotId}: {AmountKopecks} kopecks owed.",
            payload.BookingId.Value, payload.SlotId.Value, owedKopecks);
    }

    // TenantId and ClientId are nullable HERE and non-nullable on the event's in-memory facade
    // deliberately (DEC-119 addendum): the facade throws for a venue-less booking so its ~90 existing
    // readers needed no edits, but this record is the JSON that actually arrives, and JSON null is a
    // state the drain must survive rather than one it may assume away.
    private sealed record BookingConfirmedPayload(
        GuidValue? TenantId,
        GuidValue BookingId,
        GuidValue? ClientId,
        GuidValue SlotId,
        Guid? MembershipId,
        bool IsTrial,
        DateTimeOffset OccurredAtUtc,
        bool IsDiscountedTrial = false,
        BookingSubjectPayload? Subject = null,
        Guid? TeacherMembershipId = null);

    private sealed record BookingSubjectPayload(BookingSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
