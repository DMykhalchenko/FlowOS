// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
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
    private readonly IScheduleSlotRepository _slots;
    private readonly IPaymentPayerResolver _payerResolver;
    private readonly ITenantTrialPolicyRepository _trialPolicies;
    private readonly ILogger<OrderOnBookingConfirmedHandler> _logger;

    public OrderOnBookingConfirmedHandler(
        IOrderRepository orders,
        OrderProvisioner provisioner,
        IScheduleSlotRepository slots,
        IPaymentPayerResolver payerResolver,
        ITenantTrialPolicyRepository trialPolicies,
        ILogger<OrderOnBookingConfirmedHandler> logger)
    {
        _orders = orders;
        _provisioner = provisioner;
        _slots = slots;
        _payerResolver = payerResolver;
        _trialPolicies = trialPolicies;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Booking.Domain.Events.BookingConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingConfirmedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_confirmed_unreadable");

        // DEC-119/#5158 — a venue-less (platform-actor-subject) booking carries no TenantId at all.
        // OrderProvisioner.EnsureAsync has no tenant-less order to provision into, and DEC-118 keeps this
        // module's Order/CRM rails deliberately silent for a no-studio event — the practitioner's portable
        // ClientBase (Relationships, #5160) is the only authoritative record for it. Billing a venue-less
        // booking is its own, not-yet-built slice of #4542 (SlotOwner.ToPayee already anticipates a
        // practitioner payee); this consumer simply has nothing to do until then. Found and filed as #5255:
        // before this guard, TenantId/ClientId deserialized to null and `.Value` null-reference-crashed,
        // which also blocked every OTHER subscriber of this same event (OutboxDrainer wraps every
        // subscriber of one message in a single try/catch), so a venue-less booking silently poisoned its
        // own message and starved #5160's handler of ever running.
        if (payload.TenantId is null)
        {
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

        if (payload.MembershipId is null && !payload.IsTrial)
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
        else if (payload.IsTrial && payload.IsDiscountedTrial)
        {
            // The discounted price is read HERE, fresh, at confirmation — never carried on the event —
            // exactly as the non-trial branch above reads the slot's price at confirmation rather than
            // trusting a number baked in earlier. If the studio disabled or repriced the policy between the
            // claim and this drain, this falls through to the zero-debt default rather than inventing an
            // amount: an outbox handler must never throw over a policy edit race, only over unreadable data.
            var policy = await _trialPolicies.FindByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
            if (policy is { Enabled: true, Mode: TrialPricingMode.Discounted, DiscountedPriceKopecks: { } discountedPriceKopecks } && discountedPriceKopecks > 0)
            {
                amountDueKopecks = discountedPriceKopecks;
                description = "Trial class (discounted)";
            }
        }

        // Tenant-scoped (Subject.Kind == Client) and ClientId are the same axis as TenantId (DEC-119) —
        // having passed the TenantId-null guard above, a missing ClientId here is corrupt data, not a
        // legitimate venue-less shape.
        var clientId = payload.ClientId?.Value
            ?? throw new InvalidOperationException("outbox.booking_confirmed_client_id_missing");
        var payer = await _payerResolver.ResolveFromCrmClientAsync(tenantId, clientId, cancellationToken).ConfigureAwait(false);

        // Idempotent under at-least-once delivery: EnsureAsync keys on the subject reference and returns
        // the existing order untouched, so a replay writes nothing rather than a second debt.
        await _provisioner.EnsureAsync(
            tenantId,
            payee,
            payer,
            BookingPaymentOrderId.For(payload.BookingId.Value),
            amountDueKopecks,
            description,
            cancellationToken).ConfigureAwait(false);

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Order provisioned for confirmed booking {BookingId} on slot {SlotId}: {AmountKopecks} kopecks owed.",
            payload.BookingId.Value, payload.SlotId.Value, amountDueKopecks);
    }

    private sealed record BookingConfirmedPayload(
        // Both null for a venue-less (platform-actor-subject) booking — see the TenantId guard above.
        GuidValue? TenantId,
        GuidValue BookingId,
        GuidValue? ClientId,
        GuidValue SlotId,
        Guid? MembershipId,
        bool IsTrial,
        DateTimeOffset OccurredAtUtc,
        bool IsDiscountedTrial = false);

    private sealed record GuidValue(Guid Value);
}
