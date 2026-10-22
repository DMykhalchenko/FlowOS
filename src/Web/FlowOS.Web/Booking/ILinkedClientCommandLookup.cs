// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// DEC-133 (#5894) — see LinkedClientCommandLookup. An interface so a booking-path test can say which
// account it books as without standing up Identity and the profile clients behind it.
public interface ILinkedClientCommandLookup
{
    // `origin` is required on purpose: the client this command may create keeps it for good, so every caller says how the person arrived (DEC-277 D27-S1).
    Task<ResolveOrCreateLinkedClientCommand> ForAsync(TenantId tenantId, PlatformActorId actorId, ClientOrigin origin, CancellationToken cancellationToken);
}
