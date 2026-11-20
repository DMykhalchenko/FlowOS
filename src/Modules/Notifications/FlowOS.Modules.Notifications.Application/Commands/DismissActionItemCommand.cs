// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Commands;

// «Прибрати» (#9210, board ActualHostUnpaidSheet): the host clears a booking's «оплата очікується» item WITHOUT taking a payment. Only that item type is
// dismissable — every other action stands until its own thing happens — and only an item the reader can SEE: the lookup goes through the same query that fills
// the list, so an id from someone else's space closes nothing. The item closes as Expired, an informational row, for every recipient of the subject (one booking,
// one item per administrator). The DEBT is not touched: the order still owes the money; only the call to action goes. False when there was nothing to close.
public sealed record DismissActionItemCommand(ActionItemReader Reader, Guid ItemId, DateTimeOffset Now);

public sealed class DismissActionItemHandler
{
    private readonly GetOpenActionsQueryHandler _open;
    private readonly ResolveActionItemsHandler _resolve;

    public DismissActionItemHandler(GetOpenActionsQueryHandler open, ResolveActionItemsHandler resolve)
    {
        _open = open;
        _resolve = resolve;
    }

    public async Task<bool> HandleAsync(DismissActionItemCommand command, CancellationToken cancellationToken)
    {
        var visible = await _open.HandleAsync(new GetOpenActionsQuery(command.Reader, command.Now), cancellationToken).ConfigureAwait(false);
        if (visible.FirstOrDefault(i => i.Id == command.ItemId && i.Type == ActionItemType.PaymentAwaiting) is not { } item)
            return false;

        return await _resolve
            .HandleAsync(new ResolveActionItemsCommand(item.Type, item.SubjectKind, item.SubjectId, command.Now, AsExpired: true, ClosedBy: ActionItemClosedBy.Person), cancellationToken)
            .ConfigureAwait(false) > 0;
    }
}
