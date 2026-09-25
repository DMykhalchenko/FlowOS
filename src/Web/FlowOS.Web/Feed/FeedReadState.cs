// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

// #6257 — a feed cell's unread count and its two read actions, over the notifications' own read-state.
public interface IFeedReadState
{
    Task<IReadOnlyDictionary<string, int?>> GetCountsAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> cellIds, CancellationToken cancellationToken);

    // «Прочитати все» on the active cell. True when anything was marked.
    Task<bool> MarkCellReadAsync(
        PlatformActorId actorId, TenantId? tenantId, string cellId, CancellationToken cancellationToken);

    // Opening a row: its own notifications become read, whichever cell it was opened from. True when
    // anything was marked.
    Task<bool> MarkRowReadAsync(PlatformActorId actorId, Guid rowId, CancellationToken cancellationToken);
}

// Resolved PER OPERATION from a fresh scope (ADR-0014): the ring counts on every cell load while the bell
// polls on its own timer on the same circuit, and one circuit-scoped DbContext under both is #2453.
public sealed class FeedReadState : IFeedReadState
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly NotificationReadSignal _signal;

    public FeedReadState(IServiceScopeFactory scopeFactory, NotificationReadSignal signal)
    {
        _scopeFactory = scopeFactory;
        _signal = signal;
    }

    public async Task<IReadOnlyDictionary<string, int?>> GetCountsAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> cellIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var (_, unread) = await ReadUnreadAsync(scope.ServiceProvider, actorId, cancellationToken).ConfigureAwait(false);
        return FeedNotificationCells.Counts(cellIds, unread, tenantId?.Value);
    }

    public Task<bool> MarkCellReadAsync(
        PlatformActorId actorId, TenantId? tenantId, string cellId, CancellationToken cancellationToken) =>
        MarkAsync(actorId, unread => FeedNotificationCells.On(cellId, unread, tenantId?.Value), cancellationToken);

    public Task<bool> MarkRowReadAsync(PlatformActorId actorId, Guid rowId, CancellationToken cancellationToken) =>
        MarkAsync(actorId, unread => FeedNotificationCells.ForRow(rowId, unread), cancellationToken);

    private async Task<bool> MarkAsync(
        PlatformActorId actorId,
        Func<IReadOnlyList<UnreadNotificationRef>, IReadOnlyList<UnreadNotificationRef>> select,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var (refs, unread) = await ReadUnreadAsync(sp, actorId, cancellationToken).ConfigureAwait(false);
        var ids = select(unread).Select(n => new NotificationId(n.Id)).ToList();
        if (ids.Count == 0)
            return false;

        var marked = await sp.GetRequiredService<MarkNotificationsReadByIdsForRecipientHandler>()
            .HandleAsync(new MarkNotificationsReadByIdsForRecipientCommand(ids, refs, DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);

        if (marked > 0)
            _signal.Raise();

        return marked > 0;
    }

    private static async Task<(IReadOnlyList<string> Refs, IReadOnlyList<UnreadNotificationRef> Unread)> ReadUnreadAsync(
        IServiceProvider sp, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var refs = await PersonalNotificationsClient
            .ResolveRecipientRefsAsync(sp, actorId.Value, cancellationToken)
            .ConfigureAwait(false);

        var unread = await sp.GetRequiredService<GetUnreadNotificationRefsByRecipientQueryHandler>()
            .HandleAsync(new GetUnreadNotificationRefsByRecipientQuery(refs, FeedNotificationCells.CountedTemplateKeys.ToList()), cancellationToken)
            .ConfigureAwait(false);

        return (refs, unread);
    }
}
