// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// Only the TARGET studio declines (tenant-owned by the studio; the tenant scope is that enforcement).
public sealed record DeclineSlotHostingRequestCommand(TenantId StudioTenant, SlotHostingRequestId RequestId, string ReasonCode = "declined");

public sealed class DeclineSlotHostingRequestHandler
{
    private readonly ISlotHostingRequestRepository _requests;
    private readonly TimeProvider _clock;

    public DeclineSlotHostingRequestHandler(ISlotHostingRequestRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(DeclineSlotHostingRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.StudioTenant, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("slot_hosting.not_found");

        request.Decline(command.ReasonCode, _clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
