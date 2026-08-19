// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The LiqPay implementation of the platform-billing provider (#3180c). Forms the signed data+signature the
// caller posts — a hosted-capture (browser) to add a card-on-file, or a server-side token charge for a
// renewal — using the platform's OWN merchant credential (PlatformBillingOptions), never a per-tenant one.
// Amounts are UAH major units, 2 decimals, as LiqPay v3 requires.
public sealed class LiqPayBillingProvider : IBillingProvider
{
    private const int Version = 3;
    private const string Currency = "UAH";

    private readonly PlatformBillingOptions _options;

    public LiqPayBillingProvider(IOptions<PlatformBillingOptions> options) => _options = options.Value;

    public BillingProviderRequest BuildHostedCaptureRequest(BillingChargeContext context)
    {
        var payload = new
        {
            version = Version,
            public_key = _options.LiqPayPublicKey,
            // action:pay + recurringbytoken returns a reusable token FlowOS drives itself for each renewal.
            // NEVER action:subscribe — that hands the schedule to LiqPay and silently auto-enrolls (DEC-067).
            action = "pay",
            recurringbytoken = 1,
            amount = Amount(context),
            currency = Currency,
            description = context.Description,
            order_id = context.OrderId,
            server_url = context.ServerCallbackUrl,
            result_url = context.ResultUrl,
        };

        return Sign(payload);
    }

    public BillingProviderRequest BuildTokenChargeRequest(RecurringToken token, BillingChargeContext context)
    {
        if (string.IsNullOrWhiteSpace(token.Value))
            throw new InvalidOperationException("platform.billing.method_token_required");

        var payload = new
        {
            version = Version,
            public_key = _options.LiqPayPublicKey,
            // A server-side off-session charge against the saved card token (no browser, no result_url).
            action = "paytoken",
            card_token = token.Value,
            amount = Amount(context),
            currency = Currency,
            description = context.Description,
            order_id = context.OrderId,
            server_url = context.ServerCallbackUrl,
        };

        return Sign(payload);
    }

    public BillingProviderRequest BuildStatusRequest(string orderId)
    {
        if (string.IsNullOrWhiteSpace(orderId))
            throw new InvalidOperationException("platform.billing.status_order_required");

        // action:status is a read-only query — it returns the order's authoritative result and can never
        // move money, so a lost-callback recovery re-queries rather than re-charges.
        var payload = new
        {
            version = Version,
            public_key = _options.LiqPayPublicKey,
            action = "status",
            order_id = orderId,
        };

        return Sign(payload);
    }

    private static string Amount(BillingChargeContext context)
        => context.Amount.Uah.ToString("F2", CultureInfo.InvariantCulture);

    private BillingProviderRequest Sign(object payload)
    {
        var data = LiqPayBillingSignature.EncodeData(payload);
        var signature = LiqPayBillingSignature.Compute(data, _options.LiqPayPrivateKey);
        return new BillingProviderRequest(data, signature);
    }
}
