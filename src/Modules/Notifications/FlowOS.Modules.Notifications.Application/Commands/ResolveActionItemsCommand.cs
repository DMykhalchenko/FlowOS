// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Commands;

// The resolution event arrived (the occurrence was sealed, the refund was made, the seat was taken). It closes the
// item of EVERY recipient of that subject — one event, one item per administrator of a space or per person — and
// closing an already closed one is a no-op, so a redelivery changes nothing. Returns how many items it closed.
//
// `RecipientRef` narrows it to one person's item, for a subject several people can hold at once. `AsExpired` closes the
// item as Expired instead of Done, for the event that says the time ran out (a freed seat nobody took): it is then an
// informational row that says so, not one that says the person did the thing.
// `ClosedBy` says whether a person did it in the product (the host ending an alarm, clearing an unpaid booking) or the world moved (D52-T1, #11005).
public sealed record ResolveActionItemsCommand(
    ActionItemType Type, ActionItemSubjectKind SubjectKind, Guid SubjectId, DateTimeOffset Now,
    string? RecipientRef = null, bool AsExpired = false, ActionItemClosedBy ClosedBy = ActionItemClosedBy.Event,
    // #12331 — when the event happened, for a subject that can owe more than once (a refund): an item that became visible
    // after it is about a later obligation and stays open, however late or often the event is delivered.
    DateTimeOffset? ArisenUpToUtc = null,
    // #13205 — the answer was «no»: the item closes as Declined, so its row does not say the request was granted.
    bool AsDeclined = false);

public sealed class ResolveActionItemsHandler
{
    private readonly IActionItemRepository _items;

    public ResolveActionItemsHandler(IActionItemRepository items) => _items = items;

    public async Task<int> HandleAsync(ResolveActionItemsCommand command, CancellationToken cancellationToken)
    {
        var open = await _items
            .GetOpenBySubjectAsync(command.Type, command.SubjectKind, command.SubjectId, command.RecipientRef, cancellationToken)
            .ConfigureAwait(false);

        var due = command.ArisenUpToUtc is { } upTo ? open.Where(item => item.VisibleFromUtc <= upTo) : open;
        var closed = due.Count(item => command switch
        {
            { AsExpired: true } => item.CloseAsExpired(command.Now, command.ClosedBy),
            { AsDeclined: true } => item.Decline(command.Now, command.ClosedBy),
            _ => item.Resolve(command.Now, command.ClosedBy),
        });
        if (closed > 0)
            await _items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return closed;
    }
}
