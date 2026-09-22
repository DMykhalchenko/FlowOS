// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>One studio as the directory shows it. Carries the NUMBER of owners, never an owner (#5978 spec).</summary>
public sealed record StudioListItem(
    Guid Id, string Name, string Slug, TenantStatus Status, int OwnerCount, DateTimeOffset? StatusSinceUtc);

/// <param name="TotalMatches">Every studio matching the term, across all pages.</param>
/// <param name="CountsByStatus">Across ALL studios, not the matches — the header line states the whole set.</param>
public sealed record StudioPage(
    IReadOnlyList<StudioListItem> Items,
    int TotalMatches,
    IReadOnlyDictionary<TenantStatus, int> CountsByStatus);

/// <summary>An owner as an operator sees it: a person, masked where a mask is the ratified floor.</summary>
public sealed record StudioOwner(Guid AccountId, string? Email, string? PhoneMasked, AccountKeyShape KeyShape);

public sealed record StudioOwners(IReadOnlyList<StudioOwner> Items, int Total)
{
    public bool Truncated => Total > Items.Count;
}

public sealed record StudioStatusChange(
    string Action, Guid ActorId, string? LegacyActor, string? Reason, DateTimeOffset OccurredAtUtc);

public sealed record StudioCore(Guid Id, string Name, string Slug, TenantStatus Status);

/// <summary>
/// The cross-tenant reads behind <c>/platform/studios</c>. <see cref="CrossTenantReadAttribute"/> is the seam
/// <c>PlatformAdminReadPathGuardTests</c> holds: only a type in an <c>Application.PlatformAdmin</c> namespace
/// may depend on this interface, so spanning tenants is only possible from the place that also owes an
/// operator context and a read-audit entry (ADR-0022 §3).
/// </summary>
[CrossTenantRead]
public interface IPlatformAdminStudioRepository
{
    Task<StudioPage> ListAsync(string? term, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Every studio's status, right now — the same counts <see cref="ListAsync"/> computes for its
    /// header line, exposed on their own for #5990's metrics page (a current-state snapshot, not a rollup:
    /// <c>Tenant.Create</c> raises no domain event, so this cannot be read from <c>EventRollup</c>).</summary>
    Task<IReadOnlyDictionary<TenantStatus, int>> CountByStatusAsync(CancellationToken cancellationToken);

    Task<StudioCore?> FindAsync(Guid studioId, CancellationToken cancellationToken);

    Task<StudioOwners> ListOwnersAsync(Guid studioId, int cap, CancellationToken cancellationToken);

    /// <summary>Newest first, from the operator audit trail. Empty is «no entry recorded», never «no change».</summary>
    Task<IReadOnlyList<StudioStatusChange>> ListStatusChangesAsync(Guid studioId, int cap, CancellationToken cancellationToken);
}
