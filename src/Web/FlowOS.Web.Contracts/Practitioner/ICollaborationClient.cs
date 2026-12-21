// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

public interface ICollaborationClient
{
    Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #4087 — the ACTIVE subset only, for a public "Where I teach" list: an Invited/Paused/Ended
    // collaboration is not a studio this practitioner currently teaches at. Not scoped to "own" viewer —
    // any practitioner's active studios are exactly what this page is public about.
    Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #2184 — gates the Платіжна система/Підписка settings categories to independent practitioners.
    Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #4456 — targetStudioInstructorId: an existing, unlinked StudioInstructor placeholder row the host
    // designates as "this invite is for them" (avoids a duplicate roster row on accept). Null (default)
    // keeps today's behaviour — no UI caller sets this yet; the picker itself is tracked separately.
    // #5544 — invitedBy is the CALLER's own identities, and the direction of the invite is derived from
    // it: a host inviting a practitioner, or (since #4785) a practitioner asking a studio for space.
    Task<CollaborationDto> InviteAsync(
        TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy,
        CancellationToken cancellationToken, Guid? targetStudioInstructorId = null);
    // #5544 — each transition carries the caller's identities for the same reason EndAsync does: the
    // aggregate decides which party they are, and whether this transition is theirs to take.
    Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken);
    Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken);
    // #5505 — the studio's live (Active|Paused) collaborations, for the instructor roster: which of its
    // own rows is a person it may end a collaboration with.
    Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    // #5544 — the requests practitioners sent THIS studio, which only the studio may answer (DEC-129),
    // each carrying the requester's display name so the row names a person rather than a guid.
    Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    // #5505 — endedBy carries the CALLER's identities; the aggregate decides which party that makes them
    // and refuses a caller who is neither (studio_collaboration.not_a_party).
    Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken);
    Task<CollaborationDto> GrantPorukaAsync(
        CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken);
}
