// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Relationships.Application.Commands;

// TRC-INTEREST-001 (#6234). Internal sweep — no public command, so it carries no actor.
public sealed record ExpireSessionInterestRequestsCommand(DateTimeOffset Now, int BatchSize = ExpireSessionInterestRequestsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// Without this a request nobody answered stays Open forever: it keeps counting against the spam cap
// (INV-REL-010) and keeps showing as pending in the student's list.
public sealed class ExpireSessionInterestRequestsHandler
{
    private readonly ISessionInterestRequestRepository _requests;
    private readonly ILogger<ExpireSessionInterestRequestsHandler> _logger;

    public ExpireSessionInterestRequestsHandler(
        ISessionInterestRequestRepository requests,
        ILogger<ExpireSessionInterestRequestsHandler> logger)
    {
        _requests = requests;
        _logger = logger;
    }

    // COMMITTED PER ROW, not once for the batch: a single trailing save would roll back every other stale
    // request along with the one that lost its race. Returns how many this call actually expired.
    public async Task<int> HandleAsync(ExpireSessionInterestRequestsCommand command, CancellationToken cancellationToken)
    {
        var due = await _requests
            .GetOpenWithWindowReachedAsync(command.Now, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        var expired = 0;
        foreach (var request in due)
        {
            request.Expire(command.Now);

            if (await _requests.TrySaveConcurrentlyAsync(request, cancellationToken).ConfigureAwait(false))
                expired++;
            else
                // The xmin token did not match — a practitioner or the student resolved it between our read
                // and our write. That IS the fix working: the row is no longer Open and the next tick will
                // not find it.
                _logger.LogInformation(
                    "Session-interest request {RequestId} was resolved by another writer while the expiry sweep held it; left as resolved.",
                    request.Id);
        }

        return expired;
    }
}
