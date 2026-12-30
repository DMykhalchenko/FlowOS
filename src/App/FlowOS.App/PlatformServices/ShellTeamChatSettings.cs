// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.Conversations;

namespace FlowOS.App.PlatformServices;

// How the team chats notify is set where they are read, on the web: with no level the list offers no «Без звуку».
internal sealed class ShellTeamChatSettings : ITeamChatSettingsClient
{
    public Task<TeamChatNotifyLevel?> GetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) => Task.FromResult<TeamChatNotifyLevel?>(null);

    public Task<ConversationsResult<bool>> SetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, TeamChatNotifyLevel level, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The first-party API has no route for the settings of the team chats.");
}
