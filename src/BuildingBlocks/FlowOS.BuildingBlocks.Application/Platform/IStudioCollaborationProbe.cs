// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// How live the relationship between a studio and a practitioner is — the answer Relationships needs before it
/// accepts a collaboration recommendation (#6775, TRC-COLLAB-RECOMMEND-001).
/// </summary>
public enum StudioCollaborationLiveness
{
    // Nothing in flight: no collaboration, or one that has ended or been declined/withdrawn.
    None = 0,
    // An invitation is pending and not yet accepted. Kept apart from Established because a pending invite is not
    // public — a follower of both sides must not be able to learn that one exists (review of #6785).
    Invited = 1,
    // Active or Paused: the pair already works together, which is visible on the studio's roster.
    Established = 2,
}

/// <summary>
/// Asked by Relationships before it accepts a collaboration recommendation. Relationships depends only on
/// BuildingBlocks and must not reach <c>IStudioCollaborationRepository</c>, which is Practitioner-internal, so the
/// question crosses the boundary as this contract — the same shape as <see cref="IPractitionerExistenceProbe"/>.
/// The live set is the one <c>InviteCollaborationHandler</c> refuses a second invite on (Invited, Active, Paused).
/// Implemented in <c>FlowOS.Modules.Practitioner.Infrastructure</c> (#6776).
/// </summary>
public interface IStudioCollaborationProbe
{
    Task<StudioCollaborationLiveness> GetLivenessAsync(TenantId studio, PlatformActorId practitioner, CancellationToken cancellationToken);
}
