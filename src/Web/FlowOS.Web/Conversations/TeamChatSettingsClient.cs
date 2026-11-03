// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Conversations;

// #9400 (DEC-397 item 6, board NotifSettingsTeam) — the person's own choice of how the team chats of their spaces notify them: «без звуку · лише згадки · усі».
//
// The row exists only for a person who IS in a team chat (an owner, an administrator or a leader of a space). A student is never in one (INV-PRIV-003), so for them the read answers null and the write
// answers NotFound — the settings screen draws nothing and the store gets no row, and nothing says that a team chat exists.
//
// Resolved per operation from a fresh scope (ADR-0014, #2453): the settings body loads on a circuit beside other components.
public interface ITeamChatSettingsClient
{
    /// <summary>The person's level, or null when they are in no team chat. `spaceIds` is only a HINT (the claim of the active role): the team client asks the authority.</summary>
    Task<TeamChatNotifyLevel?> GetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken);

    Task<ConversationsResult<bool>> SetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, TeamChatNotifyLevel level, CancellationToken cancellationToken);
}

public sealed class TeamChatSettingsClient : ITeamChatSettingsClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITeamChatClient _teamChats;

    public TeamChatSettingsClient(IServiceScopeFactory scopeFactory, ITeamChatClient teamChats)
    {
        _scopeFactory = scopeFactory;
        _teamChats = teamChats;
    }

    public async Task<TeamChatNotifyLevel?> GetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        if (!await IsInATeamChatAsync(actorId, spaceIds, cancellationToken).ConfigureAwait(false))
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTeamChatNotifyLevelHandler>()
            .HandleAsync(new GetTeamChatNotifyLevelQuery(new PlatformActorId(actorId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<bool>> SetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, TeamChatNotifyLevel level, CancellationToken cancellationToken)
    {
        if (!await IsInATeamChatAsync(actorId, spaceIds, cancellationToken).ConfigureAwait(false))
            return ConversationsResult<bool>.NotFound();

        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<SetTeamChatNotifyLevelHandler>()
                .HandleAsync(new SetTeamChatNotifyLevelCommand(new PlatformActorId(actorId), level), cancellationToken).ConfigureAwait(false);
            return ConversationsResult<bool>.Success(true);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<bool>.Refused(ex.Message);
        }
    }

    private async Task<bool> IsInATeamChatAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        var chats = await _teamChats.ListAsync(actorId, spaceIds, cancellationToken).ConfigureAwait(false);
        return chats.Kind == ConversationsResultKind.Success && chats.Value!.Count > 0;
    }
}
