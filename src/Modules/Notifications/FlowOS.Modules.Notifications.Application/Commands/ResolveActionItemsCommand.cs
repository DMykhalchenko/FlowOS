// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Commands;

// The resolution event arrived (the occurrence was sealed, the refund was made, the seat was taken). It closes the
// item of EVERY recipient of that subject — one event, one item per administrator of a space or per person — and
// closing an already closed one is a no-op, so a redelivery changes nothing. Returns how many items it closed.
public sealed record ResolveActionItemsCommand(
    ActionItemType Type, ActionItemSubjectKind SubjectKind, Guid SubjectId, DateTimeOffset Now);

public sealed class ResolveActionItemsHandler
{
    private readonly IActionItemRepository _items;

    public ResolveActionItemsHandler(IActionItemRepository items) => _items = items;

    public async Task<int> HandleAsync(ResolveActionItemsCommand command, CancellationToken cancellationToken)
    {
        var open = await _items
            .GetOpenBySubjectAsync(command.Type, command.SubjectKind, command.SubjectId, cancellationToken)
            .ConfigureAwait(false);

        var closed = open.Count(item => item.Resolve(command.Now));
        if (closed > 0)
            await _items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return closed;
    }
}
