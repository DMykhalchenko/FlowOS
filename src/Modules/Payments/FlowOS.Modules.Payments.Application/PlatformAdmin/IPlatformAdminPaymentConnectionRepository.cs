// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.PlatformAdmin;

/// <summary>
/// A studio's payment-provider connection as an operator sees it: STATE ONLY. The credential, its version and
/// the payout destination are not on this type, so no code path from it can leak one (#6026).
/// </summary>
/// <param name="LastVerifiedAtUtc">When the provider last demonstrably accepted the credential; null until it has.</param>
/// <param name="DisconnectedAtUtc">Set only while <paramref name="Status"/> is Disconnected.</param>
public sealed record StudioPaymentConnection(
    PaymentProvider Provider,
    PaymentProviderConnectionStatus Status,
    DateTimeOffset ConnectedAtUtc,
    DateTimeOffset? DisconnectedAtUtc,
    DateTimeOffset? LastVerifiedAtUtc);

/// <summary>
/// The cross-tenant read behind the studio detail's «Оплата клієнтів» section. <see cref="CrossTenantReadAttribute"/>
/// keeps it reachable only from an <c>Application.PlatformAdmin</c> namespace (ADR-0022 §3).
/// </summary>
[CrossTenantRead]
public interface IPlatformAdminPaymentConnectionRepository
{
    /// <summary>Every provider the studio has ever connected, one row each. Empty means none, not «unknown».</summary>
    Task<IReadOnlyList<StudioPaymentConnection>> ListForStudioAsync(Guid studioId, CancellationToken cancellationToken);
}
