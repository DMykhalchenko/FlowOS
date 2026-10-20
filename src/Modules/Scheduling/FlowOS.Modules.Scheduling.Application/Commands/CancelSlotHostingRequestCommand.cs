// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// Either party cancels a PENDING request (after Confirm it IS a slot — cancelling the class is ScheduleSlot.Cancel,
// not this). When it is the TEACHER the command names the acting actor and the handler refuses a request that is
// not theirs. `By` and `CallerActorId` must be derived by the caller from the session, NEVER taken from a request
// field: a caller that passes `Studio` for a teacher skips the actor check, and the tenant scope is the studio
// side's only enforcement (the studio needs no actor — the tenant is that enforcement).
public sealed record CancelSlotHostingRequestCommand(
    TenantId StudioTenant,
    SlotHostingRequestId RequestId,
    HostingParty By,
    PlatformActorId? CallerActorId = null,
    string ReasonCode = "cancelled");

public sealed class CancelSlotHostingRequestHandler
{
    private readonly ISlotHostingRequestRepository _requests;
    private readonly TimeProvider _clock;

    public CancelSlotHostingRequestHandler(ISlotHostingRequestRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(CancelSlotHostingRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.StudioTenant, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("slot_hosting.not_found");

        if (command.By == HostingParty.Teacher && command.CallerActorId != request.RequesterActorId)
            throw new InvalidOperationException("slot_hosting.not_the_requester");

        request.Cancel(command.By, command.ReasonCode, _clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
