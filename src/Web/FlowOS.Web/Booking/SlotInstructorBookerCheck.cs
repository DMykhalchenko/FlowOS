// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #3006 — the STAFF-side answer to "is the person getting this seat the one teaching the class?".
//
// The student-facing paths already hold the booker's PlatformActorId and ask Scheduling directly. The
// admin paths do not: an operator books ON BEHALF OF a CRM client, so the only identity in hand is a
// ClientId, and a CRM client is not a person either — Client.LinkedActorId is the bridge, and it is null
// until the client links a platform identity (DEC-032).
//
// So the chain is client → actor → instructor's actor, and it breaks honestly at every link: an unlinked
// client, an unassigned slot, or an unlinked instructor all mean there is no known person to refuse, which
// is false. Refusing on a broken link would block a studio from booking its own walk-in clients.
//
// This lives in Web because it spans two modules (CRM and Scheduling) and neither may reference the other
// — the same composition-in-the-host shape the booking reads already use (#1904).
public sealed class SlotInstructorBookerCheck
{
    private readonly GetClientsByIdsQueryHandler _clients;
    private readonly IsActorSlotInstructorHandler _isSlotInstructor;

    public SlotInstructorBookerCheck(GetClientsByIdsQueryHandler clients, IsActorSlotInstructorHandler isSlotInstructor)
    {
        _clients = clients;
        _isSlotInstructor = isSlotInstructor;
    }

    public async Task<bool> ForClientAsync(TenantId tenantId, Guid clientId, Guid slotId, CancellationToken cancellationToken)
    {
        var clients = await _clients
            .HandleAsync(new GetClientsByIdsQuery(tenantId, [clientId]), cancellationToken)
            .ConfigureAwait(false);

        if (clients.Count == 0 || clients[0].LinkedActorId is not { } actorId)
            return false;

        return await _isSlotInstructor
            .HandleAsync(new IsActorSlotInstructorQuery(new ScheduleSlotId(slotId), new PlatformActorId(actorId)), cancellationToken)
            .ConfigureAwait(false);
    }
}
