// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-255 D21-S4/K11 — the expiry sweeper's unit of work. A Pending request left past its deadline becomes Expired and the class stays with the host. Cross-tenant by
// design; a bounded batch the worker repeats while a full one comes back.
public sealed record ExpireDueSubstitutionRequestsCommand(int BatchSize = 100);

public sealed class ExpireDueSubstitutionRequestsHandler
{
    private readonly ISubstitutionRequestRepository _requests;
    private readonly TimeProvider _clock;

    public ExpireDueSubstitutionRequestsHandler(ISubstitutionRequestRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task<int> HandleAsync(ExpireDueSubstitutionRequestsCommand command, CancellationToken cancellationToken)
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
