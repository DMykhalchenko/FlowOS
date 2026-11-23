// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Relationships.Application.Commands;

// Internal sweep — no public command, so it carries no actor.
public sealed record ExpireContactRequestsCommand(DateTimeOffset Now, int BatchSize = ExpireContactRequestsCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// DEC-422 item 10 (owner, D52-X7a): an ask nobody answered in ContactRequest.ExpiresAfter lapses, so its row does not stand in the person's «Потребує дії» for good and the asker may ask again.
public sealed class ExpireContactRequestsHandler
{
    private readonly IContactRequestRepository _requests;
    private readonly ILogger<ExpireContactRequestsHandler> _logger;

    public ExpireContactRequestsHandler(IContactRequestRepository requests, ILogger<ExpireContactRequestsHandler> logger)
    {
        _requests = requests;
        _logger = logger;
    }

    // COMMITTED PER ROW, not once for the batch: one trailing save would roll back every other lapsed row along with the one that lost its race to the person's answer. Returns how many this call expired.
    public async Task<int> HandleAsync(ExpireContactRequestsCommand command, CancellationToken cancellationToken)
    {
        var due = await _requests.GetOpenDueAsync(command.Now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var expired = 0;
        foreach (var request in due)
        {
            if (!request.IsDue(command.Now))
                continue;

            request.Expire(command.Now);

            if (await _requests.TrySaveConcurrentlyAsync(request, cancellationToken).ConfigureAwait(false))
                expired++;
            else
                _logger.LogInformation("Contact request {RequestId} was answered while the expiry sweep held it; left as answered.", request.Id.Value);
        }

        return expired;
    }
}
