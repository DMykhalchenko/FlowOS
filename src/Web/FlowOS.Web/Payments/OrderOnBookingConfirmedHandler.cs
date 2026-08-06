using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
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
    private readonly IScheduleSlotRepository _slots;
    private readonly IClientRepository _clients;
    private readonly ILogger<OrderOnBookingConfirmedHandler> _logger;

    public OrderOnBookingConfirmedHandler(
        IOrderRepository orders,
        OrderProvisioner provisioner,
        IScheduleSlotRepository slots,
        IClientRepository clients,
        ILogger<OrderOnBookingConfirmedHandler> logger)
    {
        _orders = orders;
        _provisioner = provisioner;
        _slots = slots;
        _clients = clients;
        _logger = logger;
    }

    public string EventType => "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingConfirmedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_confirmed_unreadable");

        // A membership already paid for this visit, in one payment made earlier for the membership itself.
        // Creating an order here would invent a debt the student does not owe and put them in a money view
        // as someone who has not paid.
        if (payload.MembershipId is not null)
            return;

        // #3674 — a trial booking owes nothing either, for the same reason: creating an order here would
        // invent a debt the student does not owe. Before IsTrial rode the event, this handler had no way to
        // see it and billed the slot's full price on a trial booking.
        //
        // This guard is unconditional on IsTrial, not on TrialPricingMode.Free — Booking has no notion of
        // pricing modes, only "was this claimed as a trial". It is correct today only because
        // TrialEligibilityLookup:48 is the sole place IsTrial=true gets requested, and it honours Free only
        // (Discounted is stored but not applied until Feature B, #3643). If Feature B ever marks a
        // Discounted-mode booking as trial too, this guard would silently stop billing its nonzero
        // discounted price — the same class of bug #3674 fixed, mirrored. A Discounted trial must carry its
        // own signal on the event (the discounted amount, not a reused IsTrial), not reuse this one.
        if (payload.IsTrial)
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var slot = await _slots
            .FindAsync(new ScheduleSlotId(payload.SlotId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);

        // No slot (deleted between confirm and drain) or no price: an unpriced class owes nothing, and a
        // zero price is a free class, not a debt of zero.
        if (slot?.PriceKopecks is not { } priceKopecks || priceKopecks <= 0)
            return;

        // The price is read HERE, at confirmation, and fixed on the order. A later edit to the class price
        // must not silently restate what someone already owes — OrderProvisioner returns an existing order
        // as it stands for exactly that reason.
        var payer = await ResolvePayerAsync(tenantId, payload.ClientId.Value, cancellationToken).ConfigureAwait(false);

        // Idempotent under at-least-once delivery: EnsureAsync keys on the subject reference and returns
        // the existing order untouched, so a replay writes nothing rather than a second debt.
        await _provisioner.EnsureAsync(
            tenantId,
            new PaymentClientId(payer),
            BookingPaymentOrderId.For(payload.BookingId.Value),
            priceKopecks,
            slot.Title,
            cancellationToken).ConfigureAwait(false);

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Order provisioned for confirmed booking {BookingId} on slot {SlotId}: {AmountKopecks} kopecks owed.",
            payload.BookingId.Value, payload.SlotId.Value, priceKopecks);
    }

    // Payments bills the claimed platform actor when the CRM client has one — the id the student's own
    // booking flow uses — and the CRM id otherwise, which is the same rule the host-added settlement path
    // follows (#3416). Choosing differently here would file a settlement and the order it settles under
    // two different people.
    private async Task<Guid> ResolvePayerAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var client = await _clients.FindAsync(new ClientId(clientId), tenantId, cancellationToken).ConfigureAwait(false);
        return client?.LinkedActorId?.Value ?? clientId;
    }

    private sealed record BookingConfirmedPayload(
        GuidValue TenantId,
        GuidValue BookingId,
        GuidValue ClientId,
        GuidValue SlotId,
        Guid? MembershipId,
        bool IsTrial,
        DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
