// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>A person chooses how the team chats of their spaces notify them. The person is the signed-in session's, never a request field.</summary>
public sealed record SetTeamChatNotifyLevelCommand(PlatformActorId Person, TeamChatNotifyLevel Level);

public sealed class SetTeamChatNotifyLevelHandler
{
    private readonly ITeamChatSettingRepository _settings;
    private readonly TimeProvider _clock;

    public SetTeamChatNotifyLevelHandler(ITeamChatSettingRepository settings, TimeProvider clock)
    {
        _settings = settings;
        _clock = clock;
    }

    public async Task HandleAsync(SetTeamChatNotifyLevelCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var existing = await _settings.FindAsync(command.Person, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            // Choosing the default stores nothing: a row exists only after a choice that differs from what a person who never chose already has.
            if (command.Level == TeamChatNotificationSetting.Default)
                return;

            await _settings.AddAsync(TeamChatNotificationSetting.Create(command.Person, command.Level, now), cancellationToken).ConfigureAwait(false);
        }
        else
        {
            existing.Change(command.Level, now);
        }

        await _settings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record GetTeamChatNotifyLevelQuery(PlatformActorId Person);

public sealed class GetTeamChatNotifyLevelHandler
{
    private readonly ITeamChatSettingRepository _settings;

    public GetTeamChatNotifyLevelHandler(ITeamChatSettingRepository settings) => _settings = settings;

    public async Task<TeamChatNotifyLevel> HandleAsync(GetTeamChatNotifyLevelQuery query, CancellationToken cancellationToken) =>
        (await _settings.FindAsync(query.Person, cancellationToken).ConfigureAwait(false))?.Level ?? TeamChatNotificationSetting.Default;
}
