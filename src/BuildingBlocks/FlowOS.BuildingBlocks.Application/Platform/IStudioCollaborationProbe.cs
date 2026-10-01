// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// Whether a studio and a practitioner already have a LIVE collaboration — Invited, Active or Paused, the same set
/// <c>InviteCollaborationHandler</c> refuses a second invite on. Asked by Relationships before it accepts a
/// collaboration recommendation (#6775, TRC-COLLAB-RECOMMEND-001). Relationships depends only on BuildingBlocks and
/// must not reach <c>IStudioCollaborationRepository</c>, which is Practitioner-internal, so the question crosses the
/// boundary as this contract — the same shape as <see cref="IPractitionerExistenceProbe"/>. Implemented in
/// <c>FlowOS.Modules.Practitioner.Infrastructure</c> (#6776).
/// </summary>
public interface IStudioCollaborationProbe
{
    Task<bool> HasLiveCollaborationAsync(TenantId studio, PlatformActorId practitioner, CancellationToken cancellationToken);
}
