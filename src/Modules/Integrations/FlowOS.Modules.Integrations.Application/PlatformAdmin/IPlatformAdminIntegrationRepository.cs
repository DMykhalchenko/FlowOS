// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.PlatformAdmin;

/// <summary>
/// One of a studio's integrations as an operator sees it: STATE ONLY. No token reference, provider account
/// reference or error text is on this type, so no code path from it can leak one (#6027).
/// </summary>
/// <param name="IsConnected">True while a credential is held and not revoked; false once revoked or disconnected.</param>
/// <param name="LastFailureAtUtc">
/// The latest recorded failure for this integration, or null when none was ever recorded. Null is «none recorded»,
/// never «healthy»: nothing here probes a provider.
/// </param>
public sealed record StudioIntegration(
    ExternalProvider Provider,
    ExternalCapability Capability,
    bool IsConnected,
    DateTimeOffset? ConnectedAtUtc,
    DateTimeOffset? LastFailureAtUtc);

/// <summary>
/// One (studio, provider, error code) group, within the window, for #5989's cross-tenant operability view.
/// Carries no idempotency key and no free-text detail — a queue-list count, never a subject (ADR-0022 §2:
/// "not audited: queue lists that carry no personal data").
/// </summary>
public sealed record IntegrationFailureGroup(
    Guid TenantId, ExternalProvider Provider, string ErrorCode, int Count, DateTimeOffset LastOccurredAtUtc);

/// <summary>
/// The cross-tenant read behind the studio detail's «Інтеграції» section, and #5989's
/// <c>/platform/integrations</c> failures section. <see cref="CrossTenantReadAttribute"/> keeps it reachable
/// only from an <c>Application.PlatformAdmin</c> namespace (ADR-0022 §3).
/// </summary>
[CrossTenantRead]
public interface IPlatformAdminIntegrationRepository
{
    /// <summary>One row per (provider, capability) the studio has ever set up. Empty means none, not «unknown».</summary>
    Task<IReadOnlyList<StudioIntegration>> ListForStudioAsync(Guid studioId, CancellationToken cancellationToken);

    /// <summary>
    /// Rows with <c>ErrorCode != null</c> (a connect or token-refresh failure — see
    /// <c>ConnectExternalProviderCommand</c>/<c>RefreshExternalTokenCommand</c>), within the window, grouped
    /// by studio, provider and error code. No cap: the operator page bounds itself by window, not by row
    /// count, the same choice <c>IPlatformAdminNotificationRepository.ListFailureGroupsAsync</c> makes.
    /// </summary>
    Task<IReadOnlyList<IntegrationFailureGroup>> ListFailureGroupsAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>
    /// The provider's row of the operator's table of providers (DEC-321, #7585): the newest event the integration event log recorded for it in
    /// any studio, and the failures it recorded since <paramref name="failuresSinceUtc"/>. Sign-in through the provider is not in the log, so
    /// it is not counted here.
    /// </summary>
    Task<ProviderActivity> GetProviderActivityAsync(ExternalProvider provider, DateTimeOffset failuresSinceUtc, CancellationToken cancellationToken);
}
