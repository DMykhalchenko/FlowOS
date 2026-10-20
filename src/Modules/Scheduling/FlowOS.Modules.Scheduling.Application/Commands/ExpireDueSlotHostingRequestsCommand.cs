// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-255 D21-K11 — the expiry sweeper's unit of work (driven by SlotHostingRequestExpirySweeper in Web). A
// Pending request left past its deadline (the class start) becomes Expired; the teacher is told and the studio's
// ActionItem is closed. Cross-tenant by design — the sweeper runs over every studio. Bounded batch: the worker
// calls again while a full batch comes back, so a backlog drains without one unbounded transaction.
public sealed record ExpireDueSlotHostingRequestsCommand(int BatchSize = 100);

public sealed class ExpireDueSlotHostingRequestsHandler
{
    private readonly ISlotHostingRequestRepository _requests;
    private readonly TimeProvider _clock;

    public ExpireDueSlotHostingRequestsHandler(ISlotHostingRequestRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task<int> HandleAsync(ExpireDueSlotHostingRequestsCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var due = await _requests.GetDuePendingAsync(now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var expired = 0;
        foreach (var request in due)
            if (request.Expire(now))
                expired++;

        if (expired > 0)
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return expired;
    }
}
