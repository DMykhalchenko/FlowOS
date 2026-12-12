// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// Who asks: the signed-in person, the client records that are theirs in the payment's space, and the space they are a host of (null when they host none).
public sealed record PaymentReceiptViewer(PlatformActorId Person, IReadOnlyCollection<Guid> CrmClientIds, TenantId? StaffOf);

public sealed record GetPaymentReceiptQuery(TenantId TenantId, PaymentId PaymentId, PaymentReceiptViewer Viewer);

// NotFound covers «no such payment», «not yours» and «this payment has no receipt» alike, so the answer tells a stranger nothing.
public enum PaymentReceiptOutcome
{
    NotFound,
    NotReady,
    Found,
}

public sealed record PaymentReceiptResult(PaymentReceiptOutcome Outcome, byte[]? Pdf = null)
{
    public static readonly PaymentReceiptResult NotFound = new(PaymentReceiptOutcome.NotFound);
    public static readonly PaymentReceiptResult NotReady = new(PaymentReceiptOutcome.NotReady);
}

// #11064 (D52-X1, owner 11.12: option 1) — the provider's receipt of one payment, fetched when it is asked for with the payee's own token and never stored.
// Only monobank acquiring has one: LiqPay and the terminal give none, and monobank documents none for a refund.
public sealed class GetPaymentReceiptQueryHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankApiClient _monobank;

    public GetPaymentReceiptQueryHandler(
        IPaymentRepository payments, IOrderRepository orders, IPaymentProviderCredentialResolver credentials, IMonobankApiClient monobank)
    {
        _payments = payments;
        _orders = orders;
        _credentials = credentials;
        _monobank = monobank;
    }

    public async Task<PaymentReceiptResult> HandleAsync(GetPaymentReceiptQuery query, CancellationToken cancellationToken)
    {
        var payment = await _payments.FindAsync(query.PaymentId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (payment is null || !HasReceipt(payment))
            return PaymentReceiptResult.NotFound;

        var order = await _orders.FindAsync(payment.OrderId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is null || !MayView(payment, order, query.Viewer))
            return PaymentReceiptResult.NotFound;

        ResolvedProviderCredential credential;
        try
        {
            credential = await _credentials.ResolveAsync(order.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);
        }
        // The payee has disconnected monobank since: there is no token to ask with.
        catch (InvalidOperationException ex) when (ex.Message == "payment.provider_not_connected")
        {
            return PaymentReceiptResult.NotReady;
        }

        var pdf = await _monobank
            .GetReceiptAsync(payment.MonobankInvoiceId!.Value.Value, credential.PlaintextCredential, cancellationToken)
            .ConfigureAwait(false);

        return pdf is null ? PaymentReceiptResult.NotReady : new PaymentReceiptResult(PaymentReceiptOutcome.Found, pdf);
    }

    public static bool HasReceipt(Payment payment) =>
        payment is { Provider: PaymentProvider.Monobank, Kind: SettlementKind.Charge, MonobankInvoiceId: not null }
        && payment.Status is PaymentStatus.Completed or PaymentStatus.RefundOwed or PaymentStatus.Refunded;

    // The payer, the teacher who was paid, or a host of the studio that was paid. A studio whose hall a teacher rented is not that payment's payee (INV-PAY-040).
    private static bool MayView(Payment payment, Order order, PaymentReceiptViewer viewer)
    {
        if (payment.ClientId.AsPlatformActorId == viewer.Person)
            return true;
        if (payment.ClientId.AsCrmClientId is { } client && viewer.CrmClientIds.Contains(client))
            return true;

        return order.Payee.Kind switch
        {
            ConnectionOwnerKind.Practitioner => order.Payee.Id == viewer.Person.Value,
            ConnectionOwnerKind.Studio => viewer.StaffOf is { } studio && order.Payee.Id == studio.Value,
            _ => false,
        };
    }
}
