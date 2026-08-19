// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Modules.Payments.Application.Security;

/// <summary>
/// #3637 — the LiqPay hosted-checkout wire payload, built in ONE place because two handlers now produce it:
/// the first checkout for an order (<c>GenerateLiqPayCheckoutHandler</c>) and the re-derivation of that same
/// checkout for a payer who left the page (<c>ResumeLiqPayCheckoutHandler</c>).
/// </summary>
/// <remarks>
/// The resume path's correctness rests on the payload being IDENTICAL to the one first issued — same
/// <c>order_id</c>, same amount, same action — so it is the same charge rather than a second one. Two copies
/// of this object would let that identity drift on the next edit to <c>paytypes</c> or <c>version</c>, and the
/// drift would be invisible: both payloads would still be valid LiqPay, just no longer the same order.
/// </remarks>
internal static class LiqPayCheckoutPayload
{
    public static object Build(
        string publicKey, string orderId, long amountKopecks, string description,
        string callbackUrl, string returnUrl, bool saveCard) => new
        {
            version = 3,
            public_key = publicKey,
            // A card-on-file save requests a reusable token via action:pay + recurringbytoken:1 — this
            // is still a one-off charge, just one that also returns a token for future off-session use.
            // action:subscribe is a DIFFERENT product (a scheduled recurring-billing subscription,
            // subscribe_periodicity etc.) and must never be used here: it would silently enroll the
            // student in recurring auto-charges they never agreed to (DEC-067 correction — the decision
            // log's original prose named action:subscribe, which was a factual error in the API mechanism,
            // not a deliberate design choice).
            action = "pay",
            // #2869 — offer the wallet methods explicitly. LiqPay renders only the ones the payer's
            // device/browser supports, so apay (Apple Pay, Safari/iOS) and gpay (Google Pay, Chrome/
            // Android) appear alongside card without excluding anyone. Card stays first as the default.
            paytypes = "card,apay,gpay,privat24,liqpay",
            recurringbytoken = saveCard ? 1 : (int?)null,
            // Amount in LiqPay is in major currency units (hryvnias), 2 decimal places.
            amount = Money.FromKopecks(amountKopecks).Uah.ToString("F2", CultureInfo.InvariantCulture),
            currency = "UAH",
            description,
            order_id = orderId,
            server_url = callbackUrl,
            result_url = returnUrl
        };
}
