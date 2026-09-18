// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;

namespace FlowOS.Web.Booking;

// DEC-133 (#5894) — see LinkedClientCommandLookup. An interface so a booking-path test can say which
// account it books as without standing up Identity and the profile clients behind it.
public interface ILinkedClientCommandLookup
{
    Task<ResolveOrCreateLinkedClientCommand> ForAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);
}
