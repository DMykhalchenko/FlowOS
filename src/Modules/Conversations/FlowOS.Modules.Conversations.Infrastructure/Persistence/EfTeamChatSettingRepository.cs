// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence;

public sealed class EfTeamChatSettingRepository : ITeamChatSettingRepository
{
    private readonly ConversationsDbContext _db;

    public EfTeamChatSettingRepository(ConversationsDbContext db) => _db = db;

    public Task<TeamChatNotificationSetting?> FindAsync(PlatformActorId person, CancellationToken cancellationToken)
        => _db.TeamChatSettings.FirstOrDefaultAsync(s => s.ActorId == person, cancellationToken);

    public async Task AddAsync(TeamChatNotificationSetting setting, CancellationToken cancellationToken)
        => await _db.TeamChatSettings.AddAsync(setting, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<PlatformActorId, TeamChatNotifyLevel>> LevelsOfAsync(IReadOnlyCollection<PlatformActorId> people, CancellationToken cancellationToken)
    {
        var ids = people.Distinct().ToList();
        var stored = ids.Count == 0
            ? []
            : await _db.TeamChatSettings.AsNoTracking().Where(s => ids.Contains(s.ActorId)).ToListAsync(cancellationToken).ConfigureAwait(false);

        var byPerson = stored.ToDictionary(s => s.ActorId, s => s.Level);
        return ids.ToDictionary(p => p, p => byPerson.TryGetValue(p, out var level) ? level : TeamChatNotificationSetting.Default);
    }

    public Task<int> RemoveOfAsync(PlatformActorId person, CancellationToken cancellationToken)
        => _db.TeamChatSettings.Where(s => s.ActorId == person).ExecuteDeleteAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
