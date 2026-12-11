// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.PlatformAdmin;

/// <summary>
/// The cross-tenant read behind a payment provider's row on <c>/platform/integrations</c>: every payee's payments, no tenant
/// predicate, so <see cref="CrossTenantReadAttribute"/> keeps it inside an <c>Application.PlatformAdmin</c> namespace (ADR-0022 §3).
/// </summary>
[CrossTenantRead]
public interface IPlatformAdminPaymentActivityRepository
{
    /// <summary>The newest settled or failed payment of the provider, and its failures since <paramref name="failuresSinceUtc"/>.</summary>
    Task<ProviderActivity> GetActivityAsync(PaymentProvider provider, DateTimeOffset failuresSinceUtc, CancellationToken cancellationToken);
}
