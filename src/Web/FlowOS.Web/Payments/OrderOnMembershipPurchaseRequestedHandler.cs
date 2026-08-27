// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3736 / ADR-0017 — an order is what is OWED, so a membership purchase must have one from the moment
/// the client asks to buy, not from the moment they reach a checkout. Same rule
/// <see cref="OrderOnBookingConfirmedHandler"/> applies to a confirmed booking, and the same failure it
/// exists to prevent: without an order at request time, the debt exists only as an inference, and any
/// later payment-initiating command provisions a brand-new order at whatever price IT was handed.
/// </summary>
/// <remarks>
/// <para>It lives in the Web layer because Web is the composition root: Payments must not reference
/// Memberships and Memberships must not reference Payments, yet the correlation needs both. Same reason
/// every existing outbox consumer lives here (#1904).</para>
///
/// <para><b>The amount and description come off the EVENT, not off the live plan.</b> That is the whole
/// point of the snapshot <c>MembershipPurchase.Request</c> freezes: <c>MembershipPlan.UpdateDetails</c>
/// can re-price and <c>Deactivate</c> can withdraw a plan at any moment, including between the client
/// pressing "buy" and this drain. Re-reading the plan here would charge one price and grant another's
/// terms. This is the one place where NOT looking something up is the correct behaviour.</para>
/// </remarks>
public sealed class OrderOnMembershipPurchaseRequestedHandler : IOutboxEventHandler
{
    private readonly IOrderRepository _orders;
    private readonly OrderProvisioner _provisioner;
    private readonly IClientRepository _clients;
    private readonly ILogger<OrderOnMembershipPurchaseRequestedHandler> _logger;

    public OrderOnMembershipPurchaseRequestedHandler(
        IOrderRepository orders,
        OrderProvisioner provisioner,
        IClientRepository clients,
        ILogger<OrderOnMembershipPurchaseRequestedHandler> logger)
    {
        _orders = orders;
        _provisioner = provisioner;
        _clients = clients;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Memberships.Domain.Events.MembershipPurchaseRequested).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<MembershipPurchaseRequestedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.membership_purchase_requested_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);
        var payer = await ResolvePayerAsync(tenantId, payload.ClientId.Value, cancellationToken).ConfigureAwait(false);

        // Unlike the booking side, there is NO zero-debt case to handle here, and this is a domain
        // guarantee rather than an assumption: MembershipPlan.EnsureSellable refuses priceKopecks <= 0
        // with membership.plan_price_invalid, naming this very chain — an amount of zero has no checkout
        // to complete, so a free plan would strand the buyer. A purchase therefore cannot carry a
        // non-positive price, and the #3656 tombstone reasoning (a zero-amount order so a later caller
        // cannot invent a debt) does not apply. If that guard is ever relaxed, this handler needs the
        // tombstone branch OrderOnBookingConfirmedHandler has.
        //
        // Idempotent under at-least-once delivery: EnsureAsync keys on the subject reference and returns
        // the existing order untouched, so a replay writes nothing rather than a second debt.
        await _provisioner.EnsureAsync(
            tenantId,
            // #4544 — a membership is sold BY THE STUDIO: it is a plan on the studio's own catalogue,
            // redeemable across its classes whoever teaches them, so the venue is the payee and this is
            // not the hoteling case (DEC-094 rule 1 is about the owner of an EVENT).
            ConnectionOwner.Studio(tenantId),
            new PaymentClientId(payer),
            MembershipPurchaseOrderId.For(payload.PurchaseId.Value),
            payload.PriceKopecks,
            payload.PlanName,
            cancellationToken).ConfigureAwait(false);

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Order provisioned for membership purchase {PurchaseId} of plan {PlanId}: {AmountKopecks} kopecks owed.",
            payload.PurchaseId.Value, payload.PlanId.Value, payload.PriceKopecks);
    }

    // DEC-032 — the same person is billed for a membership as for a class: the claimed platform actor when
    // the CRM client has one, the CRM id otherwise. Identical to OrderOnBookingConfirmedHandler's rule
    // (#3416). Choosing differently here would file a membership's settlement and its order under two
    // different people, and the two flows would disagree about who a client is.
    private async Task<Guid> ResolvePayerAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var client = await _clients.FindAsync(new ClientId(clientId), tenantId, cancellationToken).ConfigureAwait(false);
        return client?.LinkedActorId?.Value ?? clientId;
    }

    private sealed record MembershipPurchaseRequestedPayload(
        GuidValue TenantId,
        GuidValue PurchaseId,
        GuidValue ClientId,
        GuidValue PlanId,
        string PlanName,
        int VisitCount,
        bool IsUnlimited,
        int ValidityDays,
        long PriceKopecks,
        DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
