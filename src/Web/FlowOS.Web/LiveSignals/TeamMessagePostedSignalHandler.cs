// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Domain.Events;

namespace FlowOS.Web.LiveSignals;

// #9400 (DEC-397) — a message was posted in a space's team chat, so the screens of its members reload. The signal carries the CHAT id and nothing else (no text, no author): a screen
// re-reads through its own membership-checked query, so this handler cannot widen who sees what.
//
// It goes to the space's tenant scope (the owner's and the administrators' screens), to every leader's own scope (a teacher is in someone else's space, so only their actor scope reaches
// them) and to the author's own scope (their other tab or device). The leaders are asked of the kernel contract at the moment of posting — the membership of the moment, as everywhere else.
//
// Best-effort and never throws, like its sibling: a signal not published costs a screen one reload on its next read.
internal sealed class TeamMessagePostedSignalHandler(
    ILiveSignals signals,
    IEnumerable<ISpaceTeamMembers> teamMembers,
    ILogger<TeamMessagePostedSignalHandler> logger) : IOutboxEventHandler
{
    public string EventType => typeof(TeamMessagePosted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var posted = JsonSerializer.Deserialize<TeamMessagePosted>(message.Payload);
            if (posted is null)
                return;

            var signal = new LiveSignal(LiveSignalKind.ConversationMessage, posted.ConversationId.Value);
            var scopes = new HashSet<LiveSignalScope>
            {
                LiveSignalScope.ForTenant(posted.TenantId),
                LiveSignalScope.ForActor(posted.Author),
            };

            foreach (var source in teamMembers)
                foreach (var leader in await source.GetLeadersAsync(posted.TenantId, cancellationToken).ConfigureAwait(false))
                    scopes.Add(LiveSignalScope.ForActor(leader));

            foreach (var scope in scopes)
                await signals.PublishAsync(scope, signal, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live signal for outbox message {MessageId} (a team chat message) could not be published; the screen will catch up on its next read", message.Id);
        }
    }
}
