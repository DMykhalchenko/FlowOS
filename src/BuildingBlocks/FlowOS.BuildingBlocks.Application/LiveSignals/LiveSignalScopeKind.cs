// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.LiveSignals;

public enum LiveSignalScopeKind
{
    // One person's screens, by PlatformActorId.
    Actor,

    // A studio's host screens, by TenantId (D22-L2).
    Tenant,
}
