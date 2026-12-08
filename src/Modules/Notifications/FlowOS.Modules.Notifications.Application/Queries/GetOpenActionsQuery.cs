// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// «Потребує дії»: the open items visible now, ordered by deadline then class time (no special case in the query).
public sealed record GetOpenActionsQuery(ActionItemReader Reader, DateTimeOffset Now);

public sealed class GetOpenActionsQueryHandler
{
    private readonly IActionItemRepository _items;
    private readonly ActionItemAudience _audience;
    private readonly IPlatformNotificationPreferenceRepository _preferences;

    public GetOpenActionsQueryHandler(
        IActionItemRepository items, ActionItemAudience audience, IPlatformNotificationPreferenceRepository preferences)
    {
        _items = items;
        _audience = audience;
        _preferences = preferences;
    }

    public async Task<IReadOnlyList<ActionItemDto>> HandleAsync(GetOpenActionsQuery query, CancellationToken cancellationToken)
    {
        var refs = await _audience.RefsAsync(query.Reader, cancellationToken).ConfigureAwait(false);
        if (refs.Count == 0)
            return [];

        var items = await _items.GetOpenVisibleAsync(refs, query.Now, cancellationToken).ConfigureAwait(false);
        var muted = await SpaceRequestsMutedAsync(query.Reader.Actor, items, cancellationToken).ConfigureAwait(false);
        return [.. items.Where(i => IsActionable(i) && !(muted && i.Type == ActionItemType.TeacherSeekRequest)).Select(ActionItemDto.From)];
    }

    // D52-X63d(3) — «Запити просторів» off also holds the rows that already stand. Held at the read, not closed: a closed
    // row never comes back (the sweep adds one per teacher and request), so switching on again would show nothing.
    private async Task<bool> SpaceRequestsMutedAsync(
        PlatformActorId actor, IReadOnlyList<ActionItem> items, CancellationToken cancellationToken) =>
        items.Any(i => i.Type == ActionItemType.TeacherSeekRequest)
        && await _preferences.FindAsync(actor, PushSettingsCatalog.SpaceSeekKey, NotificationChannel.WebPush, cancellationToken)
            .ConfigureAwait(false) is { IsEnabled: false };

    // #8460 — «Відмітити» for a class with no studio (DEC-364) is not offered: the conduct sheet is keyed on a studio, so the person was
    // sent to a form with no way to mark anyone. Offered again when a studio-less class can be conducted. The badge counts the same list.
    private static bool IsActionable(ActionItem item) => !(item.Type == ActionItemType.MarkAttendance && item.TenantId is null);
}
