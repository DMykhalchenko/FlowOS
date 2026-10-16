// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

// The expiry sweep: closes the open items whose deadline has passed. A bounded batch per call, oldest deadline first,
// so a long outage is worked off over several ticks instead of in one transaction. Returns how many it expired.
public sealed record ExpireDueActionItemsCommand(DateTimeOffset Now, int BatchSize);

public sealed class ExpireDueActionItemsHandler
{
    private readonly IActionItemRepository _items;

    public ExpireDueActionItemsHandler(IActionItemRepository items) => _items = items;

    public async Task<int> HandleAsync(ExpireDueActionItemsCommand command, CancellationToken cancellationToken)
    {
        var due = await _items.GetDueForExpiryAsync(command.Now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var expired = due.Count(item => item.Expire(command.Now));
        if (expired > 0)
            await _items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return expired;
    }
}
