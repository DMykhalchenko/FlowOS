// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Conversations;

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
