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
