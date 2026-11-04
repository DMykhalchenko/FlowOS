// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>DEC-397 — a member writes in the team chat of a space. The tenant comes from the signed-in session, never from a request field.</summary>
public sealed record PostTeamMessageCommand(
    PlatformActorId Author, TenantId Space, string? Text, MessageContext? Context = null, IReadOnlyCollection<PlatformActorId>? Mentions = null);

public sealed record TeamMessageView(
    Guid Id, Guid Author, bool OnBehalfOfSpace, string Text, bool IsRedacted, DateTimeOffset SentAt, MessageContext? Context, IReadOnlyList<Guid>? Mentions = null);

public sealed class PostTeamMessageHandler
{
    private readonly ITeamConversationRepository _chats;
    private readonly TeamAccess _access;
    private readonly TimeProvider _clock;

    public PostTeamMessageHandler(ITeamConversationRepository chats, TeamAccess access, TimeProvider clock)
    {
        _chats = chats;
        _access = access;
        _clock = clock;
    }

    public async Task<TeamMessageView> HandleAsync(PostTeamMessageCommand command, CancellationToken cancellationToken)
    {
        // Membership first, before any chat is looked up: a stranger learns nothing about whether the chat exists.
        var role = await _access.EnsureMemberAsync(command.Author, command.Space, cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();

        var chat = await _chats.FindBySpaceAsync(command.Space, cancellationToken).ConfigureAwait(false);
        if (chat is null)
        {
            chat = TeamConversation.Open(command.Space, now);
            await _chats.AddAsync(chat, cancellationToken).ConfigureAwait(false);
        }

        // A mention is chosen from the chat's members (owner 2026-11-03); one who is not a member NOW is dropped, never an error — the ping could not reach them, and a person who left between the
        // picker and the send must not cost the author their message. Membership is asked as everywhere, on this send.
        var mentions = await MembersAmongAsync(command.Mentions, command.Space, cancellationToken).ConfigureAwait(false);

        var message = chat.Post(command.Author, onBehalfOfSpace: role == TeamRole.SpaceWriter, command.Text, now, command.Context, mentions);
        await _chats.AddMessageAsync(message, cancellationToken).ConfigureAwait(false);

        try
        {
            await _chats.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TeamConversationAlreadyExistsException)
        {
            // Two first messages of a space raced: the other one opened the chat. Post into theirs.
            var existing = await _chats.FindBySpaceAsync(command.Space, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("conversations.team_chat_missing");
            var again = existing.Post(command.Author, onBehalfOfSpace: role == TeamRole.SpaceWriter, command.Text, now, command.Context, mentions);
            await _chats.AddMessageAsync(again, cancellationToken).ConfigureAwait(false);
            await _chats.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            message = again;
        }

        return ToView(message);
    }

    private async Task<IReadOnlyCollection<PlatformActorId>> MembersAmongAsync(IReadOnlyCollection<PlatformActorId>? chosen, TenantId space, CancellationToken cancellationToken)
    {
        var members = new List<PlatformActorId>();
        foreach (var person in (chosen ?? []).Distinct())
            if (await _access.RoleAsync(person, space, cancellationToken).ConfigureAwait(false) != TeamRole.None)
                members.Add(person);

        return members;
    }

    internal static TeamMessageView ToView(TeamMessage m) =>
        new(m.Id.Value, m.Author.Value, m.OnBehalfOfSpace, m.Text, m.IsRedacted, m.SentAt, m.Context, m.MentionedActorIds);
}
