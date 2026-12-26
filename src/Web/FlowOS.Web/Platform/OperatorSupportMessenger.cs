// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.PlatformAdmin;

namespace FlowOS.Web.Platform;

// The composition root joins what Platform may not reference: the operator's message into the space's thread is the Conversations command (DEC-425).
public sealed class OperatorSupportMessenger : IOperatorSupportMessenger
{
    private readonly SendAsPlatformHandler _send;

    public OperatorSupportMessenger(SendAsPlatformHandler send) => _send = send;

    public async Task<Guid> SendToSpaceAsync(PlatformActorId @operator, TenantId space, string? text, CancellationToken cancellationToken)
    {
        var sent = await _send
            .HandleAsync(new SendAsPlatformCommand(@operator, ConversationParty.Space(space), text), cancellationToken)
            .ConfigureAwait(false);
        return sent.ConversationId.Value;
    }

    public async Task<Guid> SendToPersonAsync(PlatformActorId @operator, PlatformActorId person, string? text, CancellationToken cancellationToken)
    {
        var sent = await _send
            .HandleAsync(new SendAsPlatformCommand(@operator, ConversationParty.Person(person), text), cancellationToken)
            .ConfigureAwait(false);
        return sent.ConversationId.Value;
    }
}
