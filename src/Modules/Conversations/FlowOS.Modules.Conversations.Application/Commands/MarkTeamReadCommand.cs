// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>DEC-397 — a member has read the team chat up to this moment. Their own mark: it moves nobody else's unread counter, and it only moves forward.</summary>
public sealed record MarkTeamReadCommand(PlatformActorId Reader, TenantId Space, DateTimeOffset ReadUpTo);

public sealed class MarkTeamReadHandler
{
    private readonly ITeamConversationRepository _chats;
    private readonly TeamAccess _access;

    public MarkTeamReadHandler(ITeamConversationRepository chats, TeamAccess access)
    {
        _chats = chats;
        _access = access;
    }

    public async Task HandleAsync(MarkTeamReadCommand command, CancellationToken cancellationToken)
    {
        await _access.EnsureMemberAsync(command.Reader, command.Space, cancellationToken).ConfigureAwait(false);

        var chat = await _chats.FindBySpaceAsync(command.Space, cancellationToken).ConfigureAwait(false);
        if (chat is null)
            return;

        var mark = await _chats.FindReadMarkAsync(command.Space, chat.Id, command.Reader, cancellationToken).ConfigureAwait(false);
        if (mark is null)
            await _chats.AddReadMarkAsync(TeamReadMark.Start(chat.Id, command.Space, command.Reader, command.ReadUpTo), cancellationToken).ConfigureAwait(false);
        else if (!mark.Advance(command.ReadUpTo))
            return;

        try
        {
            await _chats.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TeamReadMarkAlreadyExistsException)
        {
            // Two first marks of one reader raced: advance the stored one.
            var stored = await _chats.FindReadMarkAsync(command.Space, chat.Id, command.Reader, cancellationToken).ConfigureAwait(false);
            if (stored is not null && stored.Advance(command.ReadUpTo))
                await _chats.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
