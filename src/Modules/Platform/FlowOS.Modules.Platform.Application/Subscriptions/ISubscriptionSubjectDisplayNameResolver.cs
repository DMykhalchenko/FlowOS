// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// The "Замовник" (customer) name printed on a rendered signing document (#6036). Mirrors
/// <c>IBillingReceiptEmailResolver</c>'s exact Studio/Practitioner split: a Studio resolves to its
/// <c>Tenant.Name</c>; a Practitioner resolves to null, because <c>FlowOSUser</c> carries no legal/display
/// name at all (DEC-126 — the account key is the phone). The caller falls back to the signer's own name
/// in that case, which is always present and validated by the time a request can open.
/// </summary>
public interface ISubscriptionSubjectDisplayNameResolver
{
    Task<string?> ResolveAsync(SubscriptionSubject subject, CancellationToken cancellationToken);
}
