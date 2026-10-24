// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Queries;

// «Потребує дії»: the open items visible now, ordered by deadline then class time (no special case in the query).
public sealed record GetOpenActionsQuery(ActionItemReader Reader, DateTimeOffset Now);

public sealed class GetOpenActionsQueryHandler
{
    private readonly IActionItemRepository _items;
    private readonly ActionItemAudience _audience;

    public GetOpenActionsQueryHandler(IActionItemRepository items, ActionItemAudience audience)
    {
        _items = items;
        _audience = audience;
    }

    public async Task<IReadOnlyList<ActionItemDto>> HandleAsync(GetOpenActionsQuery query, CancellationToken cancellationToken)
    {
        var refs = await _audience.RefsAsync(query.Reader, cancellationToken).ConfigureAwait(false);
        if (refs.Count == 0)
            return [];

        var items = await _items.GetOpenVisibleAsync(refs, query.Now, cancellationToken).ConfigureAwait(false);
        return [.. items.Where(IsActionable).Select(ActionItemDto.From)];
    }

    // #8460 — «Відмітити» for a class with no studio (DEC-364) is not offered: the conduct sheet is keyed on a studio, so the person was
    // sent to a form with no way to mark anyone. Offered again when a studio-less class can be conducted. The badge counts the same list.
    private static bool IsActionable(ActionItem item) => !(item.Type == ActionItemType.MarkAttendance && item.TenantId is null);
}

// The badge. Counts what GetOpenActions would list — the same audience, the same filter — so the number on the bell
// and the length of the list cannot disagree (D24-Q14).
public sealed record GetOpenActionCountQuery(ActionItemReader Reader, DateTimeOffset Now);

public sealed class GetOpenActionCountQueryHandler
{
    private readonly GetOpenActionsQueryHandler _open;

    public GetOpenActionCountQueryHandler(GetOpenActionsQueryHandler open) => _open = open;

    public async Task<int> HandleAsync(GetOpenActionCountQuery query, CancellationToken cancellationToken) =>
        (await _open.HandleAsync(new GetOpenActionsQuery(query.Reader, query.Now), cancellationToken).ConfigureAwait(false)).Count;
}
