using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.Conversations;

namespace FlowOS.Tests.Component;

// The team chat setting client for the screens that draw it (#9400): by default the person is in NO team chat — the row is not drawn, as for a student — and a test makes them a member by giving a level.
internal sealed class FakeTeamChatSettingsClient : ITeamChatSettingsClient
{
    public TeamChatNotifyLevel? Level { get; set; }
    public ConversationsResult<bool>? SetResult { get; set; }
    public List<TeamChatNotifyLevel> Saved { get; } = [];

    public Task<TeamChatNotifyLevel?> GetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) => Task.FromResult(Level);

    public Task<ConversationsResult<bool>> SetAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, TeamChatNotifyLevel level, CancellationToken cancellationToken)
    {
        Saved.Add(level);
        var result = SetResult ?? ConversationsResult<bool>.Success(true);
        if (result.Kind == ConversationsResultKind.Success)
            Level = level;
        return Task.FromResult(result);
    }
}
