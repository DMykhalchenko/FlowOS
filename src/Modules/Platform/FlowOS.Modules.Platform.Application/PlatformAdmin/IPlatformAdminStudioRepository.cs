// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>One studio as the directory shows it. Carries the NUMBER of owners, never an owner (#5978 spec).</summary>
public sealed record StudioListItem(
    Guid Id, string Name, string Slug, TenantStatus Status, int OwnerCount, DateTimeOffset? StatusSinceUtc,
    string? City = null, bool HasPro = false);

/// <summary>The directory's chips (D34-S1, DEC-302): every studio, the suspended ones, the ones that grant Pro right now.</summary>
public enum StudioListFilter
{
    All,
    Suspended,
    Pro,
}

/// <param name="TotalMatches">Every studio matching the term, across all pages.</param>
/// <param name="CountsByStatus">Across ALL studios, not the matches — the header line states the whole set.</param>
/// <param name="ProCount">How many studios grant Pro right now, across ALL studios — the chip «Pro N».</param>
public sealed record StudioPage(
    IReadOnlyList<StudioListItem> Items,
    int TotalMatches,
    IReadOnlyDictionary<TenantStatus, int> CountsByStatus,
    int ProCount = 0);

/// <summary>An owner as an operator sees it: a person, masked where a mask is the ratified floor. The e-mail is already masked here (D37-G3, DEC-315), so no full address reaches a page.</summary>
public sealed record StudioOwner(Guid AccountId, string? Email, string? PhoneMasked, AccountKeyShape KeyShape);

public sealed record StudioOwners(IReadOnlyList<StudioOwner> Items, int Total)
{
    public bool Truncated => Total > Items.Count;
}

public sealed record StudioStatusChange(
    string Action, Guid ActorId, string? LegacyActor, string? Reason, DateTimeOffset OccurredAtUtc);

/// <summary>An active studio's id and the free-text locality it gave — what the metrics by city (DEC-316) group on. No name, no owner.</summary>
public sealed record ActiveStudioLocality(Guid Id, string? Locality);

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
    /// <param name="onlyStatus">Only studios in this status (the «Призупинені» chip); null = every status.</param>
    /// <param name="onlyIds">Only these studios (the «Pro» chip — Platform's own subscriptions say which); null = no narrowing.</param>
    Task<StudioPage> ListAsync(
        string? term, int skip, int take, TenantStatus? onlyStatus, IReadOnlyCollection<Guid>? onlyIds, CancellationToken cancellationToken);

    /// <summary>Every studio's status, right now — the same counts <see cref="ListAsync"/> computes for its
    /// header line, exposed on their own for #5990's metrics page (a current-state snapshot, not a rollup:
    /// <c>Tenant.Create</c> raises no domain event, so this cannot be read from <c>EventRollup</c>).</summary>
    Task<IReadOnlyDictionary<TenantStatus, int>> CountByStatusAsync(CancellationToken cancellationToken);

    /// <summary>Every Active studio's id and locality (#7581). Counts-only standing, like <see cref="CountByStatusAsync"/>: the handler that uses it returns sums, never a studio.</summary>
    Task<IReadOnlyList<ActiveStudioLocality>> ListActiveLocalitiesAsync(CancellationToken cancellationToken);

    Task<StudioCore?> FindAsync(Guid studioId, CancellationToken cancellationToken);

    Task<StudioOwners> ListOwnersAsync(Guid studioId, int cap, CancellationToken cancellationToken);

    /// <summary>Newest first, from the operator audit trail. Empty is «no entry recorded», never «no change».</summary>
    Task<IReadOnlyList<StudioStatusChange>> ListStatusChangesAsync(Guid studioId, int cap, CancellationToken cancellationToken);
}
