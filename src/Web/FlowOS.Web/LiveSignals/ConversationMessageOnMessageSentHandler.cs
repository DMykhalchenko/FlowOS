// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.LiveSignals;

// #7459 (A6, D24, ADR-0026) — a message was sent, so the screens that show that conversation reload. The signal carries the
// CONVERSATION id and nothing else (no text, no author): the screen re-reads through its own authority-filtered query, so this
// handler cannot widen who sees what.
//
// It goes to the recipient's scope — the person's actor, or the space's tenant (every administrator's screen), as the blueprint's
// table says (6.2a) — and ALSO to the sender's side: the author's actor (their other tab or device) and, for a message written
// for a space, that space's tenant, so the other administrators see «пише Анна М.» arrive. Without those the sender's own second
// screen would stay stale until the next read.
//
// Best-effort and never throws: it is one subscriber of an outbox message, and OutboxDrainer wraps all of a message's subscribers
// in one try/catch — a failure here must not make the other subscribers' work look failed. A signal that is not published costs a
// screen the one reload it would have done on its next visit.
internal sealed class ConversationMessageOnMessageSentHandler(
    ILiveSignals signals,
    ILogger<ConversationMessageOnMessageSentHandler> logger) : IOutboxEventHandler
{
    public string EventType => typeof(MessageSent).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var sent = JsonSerializer.Deserialize<MessageSent>(message.Payload);
            if (sent is null)
                return;

            var signal = new LiveSignal(LiveSignalKind.ConversationMessage, sent.ConversationId.Value);
            var scopes = new HashSet<LiveSignalScope>
            {
                ScopeOf(sent.Recipient),
                ScopeOf(sent.OnBehalfOf),
                LiveSignalScope.ForActor(sent.Author),
            };

            foreach (var scope in scopes)
                await signals.PublishAsync(scope, signal, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live signal for outbox message {MessageId} (a conversation message) could not be published; the screen will catch up on its next read", message.Id);
        }
    }

    private static LiveSignalScope ScopeOf(ConversationParty party) =>
        party.IsSpace
            ? LiveSignalScope.ForTenant(new TenantId(party.Id))
            : LiveSignalScope.ForActor(new PlatformActorId(party.Id));
}
