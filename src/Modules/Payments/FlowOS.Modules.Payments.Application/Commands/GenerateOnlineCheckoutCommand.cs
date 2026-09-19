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
    string? ClientDisplayName = null);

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
        var provider = await ResolveOnlineProviderAsync(command.Payee, cancellationToken).ConfigureAwait(false);

        if (provider == PaymentProvider.Monobank)
        {
            var monoResult = await _monobank.HandleAsync(
                new CreateMonobankInvoiceCommand(
                    command.TenantId, command.ClientId, command.OrderId, command.AmountKopecks, command.Description,
                    command.MonobankWebHookUrl, command.ReturnUrl, command.SaveCard,
                    ClientDisplayName: command.ClientDisplayName, Payee: command.Payee),
                cancellationToken).ConfigureAwait(false);
            return OnlineCheckoutResult.FromMonobank(monoResult);
        }

        var liqPayResult = await _liqPay.HandleAsync(
            new GenerateLiqPayCheckoutCommand(
                command.TenantId, command.Payee, command.ClientId, command.OrderId, command.AmountKopecks,
                command.Description, command.LiqPayCallbackUrl, command.ReturnUrl, command.SaveCard,
                command.ClientDisplayName),
            cancellationToken).ConfigureAwait(false);
        return OnlineCheckoutResult.FromLiqPay(liqPayResult);
    }

    // LiqPay wins when a payee has BOTH connected — least behaviour change for the common case today,
    // where LiqPay is the established rail. When only one online rail is Connected, that one is used. When
    // neither is, this falls back to LiqPay so the existing refusal path (`payment.provider_not_connected`,
    // the demo-credential check, the missing-public-key check) still fires from the one place that already
    // carries its messaging, rather than duplicating those refusals here.
    private async Task<PaymentProvider> ResolveOnlineProviderAsync(ConnectionOwner payee, CancellationToken cancellationToken)
    {
        var connections = await _connections.GetByOwnerAsync(payee, cancellationToken).ConfigureAwait(false);
        var online = connections
            .Where(c => c.Status == PaymentProviderConnectionStatus.Connected && c.Provider.IsOnline())
            .Select(c => c.Provider)
            .ToHashSet();

        if (online.Contains(PaymentProvider.LiqPay))
            return PaymentProvider.LiqPay;
        if (online.Contains(PaymentProvider.Monobank))
            return PaymentProvider.Monobank;

        return PaymentProvider.LiqPay;
    }
}
