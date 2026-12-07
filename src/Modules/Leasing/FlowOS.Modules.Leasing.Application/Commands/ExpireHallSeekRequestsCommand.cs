// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Leasing.Application.Commands;

// Internal sweep — no public command, so it carries no actor.
public sealed record ExpireHallSeekRequestsCommand(DateTimeOffset Now, int BatchSize = ExpireHallSeekRequestsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// Without this a request nobody withdrew stays Open forever: it keeps the teacher's one active request taken and keeps showing to hosts.
public sealed class ExpireHallSeekRequestsHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly ILogger<ExpireHallSeekRequestsHandler> _logger;

    public ExpireHallSeekRequestsHandler(IHallSeekRepository requests, ILogger<ExpireHallSeekRequestsHandler> logger)
    {
        _requests = requests;
        _logger = logger;
    }

    // COMMITTED PER ROW, not once for the batch: a single trailing save would roll back every other stale request along with the one that
    // lost its race. Returns how many this call actually expired.
    public async Task<int> HandleAsync(ExpireHallSeekRequestsCommand command, CancellationToken cancellationToken)
    {
        var due = await _requests.GetOpenDueAsync(command.Now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var expired = 0;
        foreach (var request in due)
        {
            request.Expire(command.Now);

            if (await _requests.TrySaveConcurrentlyAsync(request, cancellationToken).ConfigureAwait(false))
                expired++;
            else
                _logger.LogInformation(
                    "Hall seek request {RequestId} was resolved by another writer while the expiry sweep held it; left as resolved.",
                    request.Id);
        }

        return expired;
    }
}
