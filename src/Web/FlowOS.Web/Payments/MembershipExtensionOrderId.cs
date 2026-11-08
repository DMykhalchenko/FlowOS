// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Orders;

namespace FlowOS.Web.Payments;

// #9826 (D52-M5) — the twin of MembershipPurchaseOrderId for the payment of a membership EXTENSION. Memberships and Payments hold no reference to each other, so the only link
// between an extension and the money owed for it is this opaque subject ref on the order. It carries BOTH ids: the membership (what the settlement must find) and the
// extension (the key of the record that says it was paid — one extension, one record, however many times the bank confirms).
public static class MembershipExtensionOrderId
{
    public const string Prefix = "membership-extension-";

    public static string For(Guid membershipId, Guid extensionId) => $"{Prefix}{membershipId:N}-{extensionId:N}";

    // False — never a throw — for any subject ref this convention did not produce: a handler of a settlement sees every payment. The argument is a payment's PROVIDER ORDER REF,
    // which carries a ":retry:<hex>" suffix after a first attempt expired; LiqPayAttemptReference owns that convention, so it is stripped through it.
    public static bool TryParse(string orderId, out Guid membershipId, out Guid extensionId)
    {
        var subjectRef = LiqPayAttemptReference.SubjectRefOf(orderId);
        membershipId = extensionId = default;

        if (!subjectRef.StartsWith(Prefix, StringComparison.Ordinal))
            return false;

        var parts = subjectRef[Prefix.Length..].Split('-');
        return parts.Length == 2
            && Guid.TryParseExact(parts[0], "N", out membershipId)
            && Guid.TryParseExact(parts[1], "N", out extensionId);
    }
}
