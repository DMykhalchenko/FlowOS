// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.PlatformAdmin;

namespace FlowOS.Web.Platform;

// The composition root joins what Platform may not reference: the operator's answer, close and issue link on a support thread are Conversations handlers (D52-X41, DEC-425).
public sealed class OperatorSupportThreads : IOperatorSupportThreads
{
    private readonly SupportThreadHandler _thread;
    private readonly SendAsPlatformHandler _send;
    private readonly CloseSupportThreadHandler _close;
    private readonly LinkSupportTaskHandler _link;

    public OperatorSupportThreads(
        SupportThreadHandler thread, SendAsPlatformHandler send, CloseSupportThreadHandler close, LinkSupportTaskHandler link)
    {
        _thread = thread;
        _send = send;
        _close = close;
        _link = link;
    }

    public async Task ReplyAsync(PlatformActorId @operator, Guid conversationId, string? text, CancellationToken cancellationToken)
    {
        // The counterpart is read off the thread, so a conversation that is not a support one is not found and nothing is written into it.
        var thread = await _thread.HandleAsync(new SupportThreadQuery(new ConversationId(conversationId), 1), cancellationToken).ConfigureAwait(false);
        var counterpart = thread.CounterpartKind == ConversationPartyKind.Space
            ? ConversationParty.Space(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(thread.CounterpartId))
            : ConversationParty.Person(new PlatformActorId(thread.CounterpartId));
        await _send.HandleAsync(new SendAsPlatformCommand(@operator, counterpart, text), cancellationToken).ConfigureAwait(false);
    }

    public Task CloseAsync(Guid conversationId, CancellationToken cancellationToken) =>
        _close.HandleAsync(new Modules.Conversations.Application.Commands.CloseSupportThreadCommand(new ConversationId(conversationId)), cancellationToken);

    public Task LinkTaskAsync(Guid conversationId, int? number, CancellationToken cancellationToken) =>
        _link.HandleAsync(new Modules.Conversations.Application.Commands.LinkSupportTaskCommand(new ConversationId(conversationId), number), cancellationToken);
}
