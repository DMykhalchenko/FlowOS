// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Web.Account;

// DEC-296 D33-T1 — what the owner of a suspended space is shown on /account/tenant-unavailable: the space's name
// and the display reason, a closed value. The operator's free text is not on this record and cannot be.
public sealed record SuspendedSpaceView(string Name, SuspensionDisplayReason Reason);

public interface ISuspendedSpaceClient
{
    // Null for a space that is not suspended (or does not exist): the page then has nothing of a suspension to say.
    Task<SuspendedSpaceView?> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
}
