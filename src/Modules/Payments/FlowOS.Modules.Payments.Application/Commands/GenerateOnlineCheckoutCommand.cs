// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #5047 — the checkout must go through whichever ONLINE provider the payee actually has Connected, the
// same question PaymentProviderRail.IsOnline() already answers for #5014's visibility check. Before this,
// every booking/membership checkout call site called GenerateLiqPayCheckoutHandler directly and hardcoded
// PaymentProvider.LiqPay, so a payee connected only to Monobank was shown a working "pay online" button
// that refused every click with `payment.provider_not_connected` — #5014 made the button correctly
// visible, and this closes the gap it exposed: the button now works.
// LiqPayCallbackUrl and MonobankWebHookUrl are both provided rather than one derived from the other —
// they name different routes with different shapes (LiqPay's carries `?tenantId=`, monobank's needs
// none: ProcessMonobankCallbackHandler resolves the payment by invoiceId alone), and a caller already
// knows its own base URL, so building both there is one string each rather than this handler parsing a
// URL apart to reconstruct the one it did not receive.
public sealed record GenerateOnlineCheckoutCommand(
    TenantId TenantId,
    ConnectionOwner Payee,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string LiqPayCallbackUrl,
    string MonobankWebHookUrl,
    string ReturnUrl,
    bool SaveCard = false,
    string? ClientDisplayName = null,
    // #11046 — the acquirer the PAYER chose when the payee has both connected (board PayTwoOnline). Null is a caller with no chooser (a host's pay link, a walk-in): the payee's default as before.
    PaymentProvider? Provider = null,
    // #11962 — the payer's consented analytics visitor (null without consent), passed to whichever acquirer takes the attempt.
    ConversionVisitor? Visitor = null,
    // D52-X66b (#12216) — false when the payer cannot pay on site instead (a class whose policy is Required, a membership with no on-site way): such a
    // payment is never refused at the monthly online limit, it goes through and is counted past it. True for every caller that offers an on-site way.
    bool OnSiteAlternative = true);

// A discriminated result: LiqPay hands back a form-post payload (Data/Signature), monobank a hosted
// checkout URL to redirect to. Exactly one of the two provider-specific halves is populated — which one is
// Provider's job to say, so a caller switches on Provider rather than null-checking fields.
public sealed record OnlineCheckoutResult(
    PaymentProvider Provider,
    Guid PaymentId,
    string? LiqPayData,
    string? LiqPaySignature,
    string? MonobankRedirectUrl)
{
    public static OnlineCheckoutResult FromLiqPay(LiqPayCheckoutResult result) =>
        new(PaymentProvider.LiqPay, result.PaymentId, result.Data, result.Signature, MonobankRedirectUrl: null);

    public static OnlineCheckoutResult FromMonobank(MonobankInvoiceResult result) =>
        new(PaymentProvider.Monobank, result.PaymentId, LiqPayData: null, LiqPaySignature: null, result.PageUrl);
}

public sealed class GenerateOnlineCheckoutHandler
{
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly GenerateLiqPayCheckoutHandler _liqPay;
    private readonly CreateMonobankInvoiceHandler _monobank;

    public GenerateOnlineCheckoutHandler(
        IPaymentProviderConnectionRepository connections,
        GenerateLiqPayCheckoutHandler liqPay,
        CreateMonobankInvoiceHandler monobank)
    {
        _connections = connections;
        _liqPay = liqPay;
        _monobank = monobank;
    }

    public async Task<OnlineCheckoutResult> HandleAsync(GenerateOnlineCheckoutCommand command, CancellationToken cancellationToken)
    {
        var provider = await ResolveOnlineProviderAsync(command.Payee, command.Provider, cancellationToken).ConfigureAwait(false);

        if (provider == PaymentProvider.Monobank)
        {
            var monoResult = await _monobank.HandleAsync(
                new CreateMonobankInvoiceCommand(
                    command.TenantId, command.ClientId, command.OrderId, command.AmountKopecks, command.Description,
                    command.MonobankWebHookUrl, command.ReturnUrl, command.SaveCard,
                    ClientDisplayName: command.ClientDisplayName, Payee: command.Payee, Visitor: command.Visitor,
                    OnSiteAlternative: command.OnSiteAlternative),
                cancellationToken).ConfigureAwait(false);
            return OnlineCheckoutResult.FromMonobank(monoResult);
        }

        var liqPayResult = await _liqPay.HandleAsync(
            new GenerateLiqPayCheckoutCommand(
                command.TenantId, command.Payee, command.ClientId, command.OrderId, command.AmountKopecks,
                command.Description, command.LiqPayCallbackUrl, command.ReturnUrl, command.SaveCard,
                command.ClientDisplayName, command.Visitor, command.OnSiteAlternative),
            cancellationToken).ConfigureAwait(false);
        return OnlineCheckoutResult.FromLiqPay(liqPayResult);
    }

    // #11046 — the online acquirers this payee has Connected, in one fixed order (the provider's own number: monobank, then LiqPay), so a pay step draws one row per element and preselects the
    // first. One element is today's single «Карткою» row; none means there is nothing to pay online with.
    public async Task<IReadOnlyList<PaymentProvider>> ConnectedOnlineProvidersAsync(ConnectionOwner payee, CancellationToken cancellationToken)
    {
        var connections = await _connections.GetByOwnerAsync(payee, cancellationToken).ConfigureAwait(false);
        return connections
            .Where(c => c.Status == PaymentProviderConnectionStatus.Connected && c.Provider.IsOnline())
            .Select(c => c.Provider)
            .Distinct()
            .OrderBy(p => (int)p)
            .ToList();
    }

    // The payer's choice, when there is one, must be an acquirer the payee really has Connected — a value from a stale sheet or a tampered request is refused, never routed to a provider the payee
    // did not connect. With no choice: LiqPay wins when a payee has BOTH connected (least behaviour change for a caller that has no chooser), the one connected rail otherwise, and LiqPay's own
    // refusal when neither is, so the existing messaging (`payment.provider_not_connected`, the demo-credential and missing-public-key checks) still fires from the one place that carries it.
    private async Task<PaymentProvider> ResolveOnlineProviderAsync(ConnectionOwner payee, PaymentProvider? chosen, CancellationToken cancellationToken)
    {
        var online = await ConnectedOnlineProvidersAsync(payee, cancellationToken).ConfigureAwait(false);

        if (chosen is { } wanted)
            return online.Contains(wanted) ? wanted : throw new InvalidOperationException("payment.provider_not_connected");

        if (online.Contains(PaymentProvider.LiqPay))
            return PaymentProvider.LiqPay;
        if (online.Contains(PaymentProvider.Monobank))
            return PaymentProvider.Monobank;

        return PaymentProvider.LiqPay;
    }
}
