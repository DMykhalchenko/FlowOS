// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Platform;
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
// It goes to the recipient's scope — the person's actor, or for a space each owner's and administrator's own actor scope — and ALSO to
// the sender's side: the author's actor (their other tab or device) and, for a message written for a space, the same administrators,
// so they see «пише Анна М.» arrive. Without those the sender's own second screen would stay stale until the next read.
// Never the space's TENANT scope (#9427): it is heard by anyone whose session carries that tenant — a student or teacher of the
// studio among them — and «a conversation of the space changed» is activity they must not learn (INV-PRIV-003).
//
// Best-effort and never throws: it is one subscriber of an outbox message, and OutboxDrainer wraps all of a message's subscribers
// in one try/catch — a failure here must not make the other subscribers' work look failed. A signal that is not published costs a
// screen the one reload it would have done on its next visit.
internal sealed class ConversationMessageOnMessageSentHandler(
    ILiveSignals signals,
    ISpaceAuthority authority,
    ILogger<ConversationMessageOnMessageSentHandler> logger) : IOutboxEventHandler
{
    public string EventType => typeof(MessageSent).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var sent = JsonSerializer.Deserialize<MessageSent>(message.Payload);
            // D52-X60: no signal for the founder's welcome, so the unread count it adds rings no sound (EventSoundListener rings on a rise
            // it hears); a screen shows the welcome on its next read.
            if (sent is null || sent.Kind.IsWelcome())
                return;

            var signal = new LiveSignal(LiveSignalKind.ConversationMessage, sent.ConversationId.Value);
            var scopes = new HashSet<LiveSignalScope> { LiveSignalScope.ForActor(sent.Author) };
            await AddScopesOfAsync(scopes, sent.Recipient, cancellationToken).ConfigureAwait(false);
            await AddScopesOfAsync(scopes, sent.OnBehalfOf, cancellationToken).ConfigureAwait(false);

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

    private async Task AddScopesOfAsync(HashSet<LiveSignalScope> scopes, ConversationParty party, CancellationToken cancellationToken)
    {
        // The platform is no person to signal: its operators read their own side (DEC-425).
        if (party.IsPlatform)
            return;

        if (!party.IsSpace)
        {
            scopes.Add(LiveSignalScope.ForActor(new PlatformActorId(party.Id)));
            return;
        }

        foreach (var admin in await authority.GetOwnersAndAdminsAsync(new TenantId(party.Id), cancellationToken).ConfigureAwait(false))
            scopes.Add(LiveSignalScope.ForActor(admin));
    }
}
