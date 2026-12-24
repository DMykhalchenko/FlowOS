// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Access;

/// <summary>The owner invites a person with a FlowOS account, found by the email of the account, to administer the space (DEC-257).</summary>
public sealed record InviteSpaceAdministratorCommand(TenantId Space, PlatformActorId Inviter, string InviteeEmail);

/// <summary>The invited person accepts; only then does the invitation grant anything.</summary>
public sealed record AcceptSpaceInvitationCommand(TenantId Space, PlatformActorId Invitee);

/// <summary>The owner takes an administrator's access away, or withdraws an invitation that was not accepted.</summary>
public sealed record RemoveSpaceAdministratorCommand(TenantId Space, PlatformActorId Remover, PlatformActorId Member);

/// <summary>#13414 — the owner offers the space to one of its administrators; nothing changes until they accept.</summary>
public sealed record OfferSpaceOwnershipCommand(TenantId Space, PlatformActorId Owner, PlatformActorId Candidate);

public sealed record WithdrawSpaceOwnershipOfferCommand(TenantId Space, PlatformActorId Owner);

public sealed record AcceptSpaceOwnershipCommand(TenantId Space, PlatformActorId Candidate);

public sealed record DeclineSpaceOwnershipCommand(TenantId Space, PlatformActorId Candidate);
