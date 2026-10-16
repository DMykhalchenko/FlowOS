// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Queries;

// The inbox shows a closed action as an informational row (D14-H8): it happened, nothing is left to do.
public sealed record GetClosedActionsQuery(ActionItemReader Reader, int Take);

public sealed class GetClosedActionsQueryHandler
{
    private readonly IActionItemRepository _items;
    private readonly ActionItemAudience _audience;

    public GetClosedActionsQueryHandler(IActionItemRepository items, ActionItemAudience audience)
    {
        _items = items;
        _audience = audience;
    }

    public async Task<IReadOnlyList<ActionItemDto>> HandleAsync(GetClosedActionsQuery query, CancellationToken cancellationToken)
    {
        var refs = await _audience.RefsAsync(query.Reader, cancellationToken).ConfigureAwait(false);
        if (refs.Count == 0)
            return [];

        var items = await _items.GetClosedAsync(refs, query.Take, cancellationToken).ConfigureAwait(false);
        return [.. items.Select(ActionItemDto.From)];
    }
}
