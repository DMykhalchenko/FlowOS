// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Domain.Events;

// DEC-257 / #9859 — the life of an invitation to administer a space. Consumed by Notifications' «Потребує дії» (the invited person's row «Доступ · <простір>» opens on the first
// event and closes on either of the others), so the invitee finds the invitation where every other invitation is answered.
//
// The invitee is a person and the space is a tenant: these carry both ids and no name or e-mail.
public sealed record SpaceAdministratorInvited(
    TenantId Space, Guid MemberId, PlatformActorId Invitee, PlatformActorId InvitedBy, DateTimeOffset OccurredAtUtc);

public sealed record SpaceInvitationAccepted(TenantId Space, Guid MemberId, PlatformActorId Invitee, DateTimeOffset OccurredAtUtc);

// The owner took the invitation back before it was accepted. An administrator who is removed has accepted already and raises nothing: their row simply ends.
public sealed record SpaceInvitationWithdrawn(TenantId Space, Guid MemberId, PlatformActorId Invitee, DateTimeOffset OccurredAtUtc);

public sealed record SpaceOwnershipOffered(TenantId Space, Guid MemberId, PlatformActorId Candidate, PlatformActorId Owner, DateTimeOffset OccurredAtUtc);

public sealed record SpaceOwnershipOfferWithdrawn(TenantId Space, Guid MemberId, PlatformActorId Candidate, DateTimeOffset OccurredAtUtc);

public sealed record SpaceOwnershipOfferDeclined(TenantId Space, Guid MemberId, PlatformActorId Candidate, DateTimeOffset OccurredAtUtc);

public sealed record SpaceOwnershipTransferred(TenantId Space, Guid MemberId, PlatformActorId NewOwner, PlatformActorId FormerOwner, DateTimeOffset OccurredAtUtc);
