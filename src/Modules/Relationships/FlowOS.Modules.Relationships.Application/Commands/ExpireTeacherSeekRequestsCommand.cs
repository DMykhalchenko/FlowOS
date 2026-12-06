// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Relationships.Application.Commands;

// Internal sweep — no public command, so it carries no actor.
public sealed record ExpireTeacherSeekRequestsCommand(DateTimeOffset Now, int BatchSize = ExpireTeacherSeekRequestsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// Without this a request nobody withdrew stays Open forever: it keeps the discipline taken for its space and keeps showing on the public page.
public sealed class ExpireTeacherSeekRequestsHandler
{
    private readonly ITeacherSeekRepository _requests;
    private readonly ILogger<ExpireTeacherSeekRequestsHandler> _logger;

    public ExpireTeacherSeekRequestsHandler(ITeacherSeekRepository requests, ILogger<ExpireTeacherSeekRequestsHandler> logger)
    {
        _requests = requests;
        _logger = logger;
    }

    // COMMITTED PER ROW, not once for the batch: a single trailing save would roll back every other stale request along with the one that
    // lost its race. Returns how many this call actually expired.
    public async Task<int> HandleAsync(ExpireTeacherSeekRequestsCommand command, CancellationToken cancellationToken)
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
                    "Teacher seek request {RequestId} was resolved by another writer while the expiry sweep held it; left as resolved.",
                    request.Id);
        }

        return expired;
    }
}
