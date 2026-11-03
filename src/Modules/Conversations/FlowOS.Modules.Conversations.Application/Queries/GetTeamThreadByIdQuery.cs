// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>DEC-397 — the team chat by its OWN id, the address `/me/messages/c/{id}` carries (D12-I: one entity, one address). The space is learned from the chat and then asked about.</summary>
public sealed record GetTeamThreadByIdQuery(PlatformActorId Reader, TeamConversationId Chat, MessageCursor? Before = null, int Take = 30);

/// <summary>
/// An id that is no team chat and an id of a chat the reader is not a member of answer the SAME way — <see cref="DomainErrorCodes.Conversations.NotAParticipant"/> — and do the same
/// work: for an unknown id the membership is still asked, of a space drawn at random, so neither the message nor the cost tells «does not exist» from «not yours» (INV-PRIV-003).
/// </summary>
public sealed class GetTeamThreadByIdHandler
{
    private readonly ITeamConversationRepository _chats;
    private readonly TeamAccess _access;
    private readonly GetTeamThreadHandler _thread;

    public GetTeamThreadByIdHandler(ITeamConversationRepository chats, TeamAccess access, GetTeamThreadHandler thread)
    {
        _chats = chats;
        _access = access;
        _thread = thread;
    }

    /// <summary>Whether this id is a team chat the reader belongs to — one lookup and one membership question, no thread read. The same work for an unknown id as for a chat of another space.</summary>
    public async Task<bool> IsMemberAsync(PlatformActorId reader, TeamConversationId chatId, CancellationToken cancellationToken)
    {
        var chat = await _chats.FindByIdAsync(chatId, cancellationToken).ConfigureAwait(false);
        return await _access.RoleAsync(reader, chat?.TenantId ?? TenantId.New(), cancellationToken).ConfigureAwait(false) != TeamRole.None && chat is not null;
    }

    public async Task<TeamThreadView> HandleAsync(GetTeamThreadByIdQuery query, CancellationToken cancellationToken)
    {
        var chat = await _chats.FindByIdAsync(query.Chat, cancellationToken).ConfigureAwait(false);
        if (chat is null)
        {
            _ = await _access.RoleAsync(query.Reader, TenantId.New(), cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(DomainErrorCodes.Conversations.NotAParticipant);
        }

        return await _thread.HandleAsync(new GetTeamThreadQuery(query.Reader, chat.TenantId, query.Before, query.Take), cancellationToken).ConfigureAwait(false);
    }
}
