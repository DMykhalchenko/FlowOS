// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;

using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Access;

/// <summary>One person of «Доступи»: the owner, an administrator, or someone invited who has not accepted.</summary>
public sealed record SpaceAccessPerson(
    PlatformActorId ActorId, string DisplayName, string? AvatarUrl, SpaceRole Role, SpaceMemberStatus Status, DateTimeOffset? JoinedAtUtc, bool IsViewer);

/// <param name="ViewerIsOwner">The viewer may invite and remove; an administrator reads the list only (DEC-257).</param>
public sealed record SpaceAccessView(IReadOnlyList<SpaceAccessPerson> Owners, IReadOnlyList<SpaceAccessPerson> Administrators, bool ViewerIsOwner);

public sealed record SpaceAccessResult(bool Success, string? ErrorCode)
{
    public static SpaceAccessResult Ok() => new(true, null);

    public static SpaceAccessResult Fail(string errorCode) => new(false, errorCode);
}

// «Доступи» of a space (DEC-257, boards Access*, DeskAccess*). The viewer is passed by the caller, as ClientNoteAccess does: a client resolves its handlers from a
// fresh child scope per operation (ADR-0014), so it cannot read the circuit's own person.
/// <summary>What the invited person is shown of their invitation (board AccessInviteReceive).</summary>
public sealed record SpaceInvitationView(string SpaceName, string InviterName);

/// <summary>#13414 — a space this person alone owns (board PrivacyDeleteOwner): whom it can be handed to, and the offer that is waiting for an answer.</summary>
public sealed record OwnedSpaceView(
    TenantId Space, string SpaceName, IReadOnlyList<SpaceAccessPerson> Administrators, SpaceAccessPerson? OfferedTo, DateTimeOffset? OfferedAtUtc);

/// <summary>What the offered administrator is shown (board OwnershipReceive).</summary>
public sealed record SpaceOwnershipOfferView(string SpaceName, string OwnerName, bool SpaceHasPaidTariff);

public interface ISpaceAccessClient
{
    Task<IReadOnlyList<OwnedSpaceView>> GetSolelyOwnedSpacesAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task<SpaceAccessResult> OfferOwnershipAsync(TenantId space, PlatformActorId owner, PlatformActorId candidate, CancellationToken cancellationToken);

    Task<SpaceAccessResult> WithdrawOwnershipAsync(TenantId space, PlatformActorId owner, CancellationToken cancellationToken);

    /// <summary>The offer open to this person for this space, or null when there is none any more.</summary>
    Task<SpaceOwnershipOfferView?> GetOwnershipOfferAsync(TenantId space, PlatformActorId candidate, CancellationToken cancellationToken);

    Task<SpaceAccessResult> AcceptOwnershipAsync(TenantId space, PlatformActorId candidate, CancellationToken cancellationToken);

    Task<SpaceAccessResult> DeclineOwnershipAsync(TenantId space, PlatformActorId candidate, CancellationToken cancellationToken);

    /// <summary>The invitation of this person to this space, or null when it is no longer waiting (accepted, withdrawn).</summary>
    Task<SpaceInvitationView?> GetInvitationAsync(TenantId space, PlatformActorId invitee, CancellationToken cancellationToken);

    Task<SpaceAccessResult> AcceptInvitationAsync(TenantId space, PlatformActorId invitee, CancellationToken cancellationToken);

    Task<SpaceAccessView> GetAsync(TenantId space, PlatformActorId viewer, CancellationToken cancellationToken);

    Task<SpaceAccessResult> InviteAsync(TenantId space, PlatformActorId viewer, string email, CancellationToken cancellationToken);

    Task<SpaceAccessResult> RemoveAsync(TenantId space, PlatformActorId viewer, PlatformActorId member, CancellationToken cancellationToken);
}
