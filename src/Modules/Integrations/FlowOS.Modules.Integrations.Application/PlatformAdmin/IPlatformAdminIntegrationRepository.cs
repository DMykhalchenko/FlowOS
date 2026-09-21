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
/// The cross-tenant read behind the studio detail's «Інтеграції» section. <see cref="CrossTenantReadAttribute"/>
/// keeps it reachable only from an <c>Application.PlatformAdmin</c> namespace (ADR-0022 §3).
/// </summary>
[CrossTenantRead]
public interface IPlatformAdminIntegrationRepository
{
    /// <summary>One row per (provider, capability) the studio has ever set up. Empty means none, not «unknown».</summary>
    Task<IReadOnlyList<StudioIntegration>> ListForStudioAsync(Guid studioId, CancellationToken cancellationToken);
}
