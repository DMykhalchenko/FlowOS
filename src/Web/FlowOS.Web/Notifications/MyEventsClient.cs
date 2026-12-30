// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Notifications.ActionItems;

namespace FlowOS.Web.Notifications;

/// <summary>«Події» for a reader that is not a page of the host: every row carries what a press opens (#13850).</summary>
internal sealed class MyEventsClient(IPersonalNotificationsClient notifications, IActionItemsClient actions, IMyEventRows rows, ILogger<MyEventsClient> logger) : IMyEventsClient
{
    // How many closed actions «Події» reads: the informational rows of the history (D14-H8). A page of history, not the archive.
    public const int ClosedTake = 30;

    // The page of the web: the sheets of a live action are there, and only there.
    private const string EventsRoute = "/me/notifications";

    public async Task<IReadOnlyList<MyEvent>> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var mine = ValueOf(await notifications.GetMyNotificationsAsync(actor.Value, cancellationToken));
        var (open, closed) = await ReadActionsAsync(actor.Value, cancellationToken);
        return [.. rows.Build(mine, open, closed).Select(Complete)];
    }

    public async Task<int> CountNewAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        ValueOf(await notifications.GetMyUnreadCountAsync(actor.Value, cancellationToken));

    public async Task ReadAllAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        ValueOf(await notifications.MarkMyNotificationsReadAsync(actor.Value, cancellationToken));

    public async Task ReadAsync(PlatformActorId actor, Guid eventId, CancellationToken cancellationToken) =>
        ValueOf(await notifications.MarkOneReadAsync(actor.Value, eventId, cancellationToken));

    public async Task HideAsync(PlatformActorId actor, Guid eventId, CancellationToken cancellationToken) =>
        ValueOf(await notifications.HideOneAsync(actor.Value, eventId, cancellationToken));

    private static T ValueOf<T>(NotificationsAdminResult<T> result) =>
        result.Kind == NotificationsAdminResultKind.Success ? result.Value! : throw new InvalidOperationException("The events of the person were not answered.");

    // The actions are an addition to the history, not the history: a failed read leaves them out rather than the list.
    private async Task<(IReadOnlyList<ActionItemRow> Open, IReadOnlyList<ActionItemRow> Closed)> ReadActionsAsync(Guid actor, CancellationToken cancellationToken)
    {
        try
        {
            return (await actions.GetOpenAsync(actor, cancellationToken), await actions.GetClosedAsync(actor, ClosedTake, cancellationToken));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "The actions of the events could not be read.");
            return ([], []);
        }
    }

    private MyEvent Complete(MyEventSource source) => source switch
    {
        { Notification: { } notification } => source.Row with { Detail = rows.DetailOf(notification) },
        { Row.Kind: MyEventKind.ClosedAction, Action: { } done } => source.Row with { Detail = rows.DetailOf(done, done: true) },
        { Row.Opens: true, Action: { } live } => ActionItemSheets.KindOf(live) switch
        {
            ActionItemSheetKind.Class => source.Row with { Detail = rows.DetailOf(live, done: false) },
            ActionItemSheetKind.HallSeekMatch => source.Row with { Href = ActionItemSheets.HallSeekMatchHref(live.Item.SubjectId) },
            _ => source.Row with { Href = EventsRoute },
        },
        _ => source.Row,
    };
}
