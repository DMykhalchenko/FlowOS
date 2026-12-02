// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

// #9826 (D52-M5) — the studio takes payment for a membership EXTENSION: «Прийняти оплату» for a membership, as PayQr is for a booking. The extension is already saved
// when this is asked (the boards: the extension first, the payment follows); the order carries the membership and the extension ids (MembershipExtensionOrderId), so a
// settlement finds both and records the extension as paid once.
public interface IMembershipExtensionPaymentClient
{
    // Opens — or hands back the live — checkout for this extension. A repeated call with the same extension id never charges twice: the order is keyed by it.
    Task<MembershipExtensionCheckout> StartAsync(
        TenantId tenantId, Guid membershipId, Guid clientId, Guid extensionId, long amountKopecks, string description, string? clientDisplayName,
        string baseUrl, CancellationToken cancellationToken);

    // What the QR sheet polls: has the bank confirmed. Null when the payment does not resolve for this tenant.
    Task<MembershipExtensionPaymentState?> GetStateAsync(TenantId tenantId, Guid paymentId, CancellationToken cancellationToken);
}

public sealed record MembershipExtensionCheckout(OnlineCheckoutResult? Checkout, QrCodeSvg? Qr, string? ErrorCode);

public enum MembershipExtensionPaymentState
{
    Waiting,
    Paid,
    Failed,
}

// #11962 — conversionVisitor is circuit-scoped and taken from the constructor, not from the per-operation child scope.
public sealed class MembershipExtensionPaymentClient(
    IServiceScopeFactory scopeFactory, ILogger<MembershipExtensionPaymentClient> logger, FlowOS.Web.Analytics.CheckoutConversionVisitor? conversionVisitor = null)
    : IMembershipExtensionPaymentClient
{
    public async Task<MembershipExtensionCheckout> StartAsync(
        TenantId tenantId, Guid membershipId, Guid clientId, Guid extensionId, long amountKopecks, string description, string? clientDisplayName,
        string baseUrl, CancellationToken cancellationToken)
    {
        if (amountKopecks <= 0)
            return new(null, null, "payment.amount_invalid");

        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var orderRef = MembershipExtensionOrderId.For(membershipId, extensionId);
        var liqPayCallbackUrl = $"{baseUrl}/payments/callback?tenantId={tenantId.Value}";
        var monobankWebHookUrl = $"{baseUrl}/payments/mono/callback";
        var returnUrl = $"{baseUrl}/me/feed?group=memberships";

        var existing = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenantId, orderRef), cancellationToken).ConfigureAwait(false);

        // A call that comes again for the same extension — the sheet reopened, a second tap — gets the live attempt back, never a second charge.
        if (existing.OutstandingKopecks is not null)
        {
            switch (await CheckoutResumption.TryResumeAsync(sp, tenantId, orderRef, existing, liqPayCallbackUrl, returnUrl, cancellationToken).ConfigureAwait(false))
            {
                case CheckoutResumption.Outcome.Resumed resumed:
                    return new(resumed.Checkout, QrFor(resumed.Checkout), null);
                case CheckoutResumption.Outcome.StillLive:
                    return new(null, null, "payment.checkout_still_open");
                case CheckoutResumption.Outcome.Proceed proceed:
                    existing = proceed.Status;
                    break;
            }

            if (!existing.CanOpenCheckout)
                return new(null, null, "payment.order_already_settled");
        }

        try
        {
            var checkout = await sp.GetRequiredService<GenerateOnlineCheckoutHandler>().HandleAsync(
                new GenerateOnlineCheckoutCommand(
                    tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(clientId), orderRef, amountKopecks, description,
                    liqPayCallbackUrl, monobankWebHookUrl, returnUrl, ClientDisplayName: clientDisplayName, Visitor: conversionVisitor?.Value),
                cancellationToken).ConfigureAwait(false);
            return new(checkout, QrFor(checkout), null);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A refusal is an answer, not an error — but nothing else would record WHICH one.
            logger.LogInformation("Checkout for extension {ExtensionId} of membership {MembershipId} refused: {Code}", extensionId, membershipId, ex.Message);
            return new(null, null, ex.Message);
        }
    }

    public async Task<MembershipExtensionPaymentState?> GetStateAsync(TenantId tenantId, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var payment = await scope.ServiceProvider.GetRequiredService<IPaymentRepository>()
            .FindAsync(new PaymentId(paymentId), tenantId, cancellationToken).ConfigureAwait(false);

        return payment?.Status switch
        {
            null => null,
            PaymentStatus.Completed or PaymentStatus.Accepted => MembershipExtensionPaymentState.Paid,
            PaymentStatus.Failed or PaymentStatus.Expired => MembershipExtensionPaymentState.Failed,
            _ => MembershipExtensionPaymentState.Waiting,
        };
    }

    // Only a monobank page has something to scan: the page URL is the QR's payload. A card form (LiqPay) opens in the browser instead.
    private static QrCodeSvg? QrFor(OnlineCheckoutResult checkout) =>
        checkout.MonobankRedirectUrl is { Length: > 0 } url ? QrCodeSvg.Encode(url) : null;
}
