// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Orders;

namespace FlowOS.Web.Payments;

// #6088 / #5950 — the only link between a Shop Order and its Payments settlement: no FK exists (Shop
// must not reference Payments, and Payments is deliberately unaware of shop orders too — module
// boundaries). Same shape as BookingPaymentOrderId/MembershipPurchaseOrderId, deliberately: ADR-0017's
// subject-ref convention extended to a third kind of obligation rather than forked for it.
public static class ShopOrderPaymentOrderId
{
    public const string Prefix = "shop-order-";

    public static string For(Guid orderId) => Prefix + orderId;

    public static bool TryParseOrderId(string orderId, out Guid shopOrderId)
    {
        var subjectRef = LiqPayAttemptReference.SubjectRefOf(orderId);

        if (subjectRef.StartsWith(Prefix, StringComparison.Ordinal)
            && Guid.TryParse(subjectRef.AsSpan(Prefix.Length), out var parsed))
        {
            shopOrderId = parsed;
            return true;
        }

        shopOrderId = default;
        return false;
    }
}
