// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// DEC-397 item 6 — choosing how the team chats notify a person: a person who never chose reads as the default and has no row, a choice that differs is stored, choosing the default again stores nothing new.
public sealed class TeamChatSettingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly FakeSettings _settings = new();
    private readonly MutableClock _clock = new(Now);

    private SetTeamChatNotifyLevelHandler Setter() => new(_settings, _clock);

    private GetTeamChatNotifyLevelHandler Getter() => new(_settings);

    [Fact]
    public async Task APersonWhoNeverChose_ReadsAsTheDefault_AndHasNoRow()
    {
        Assert.Equal(TeamChatNotifyLevel.MentionsOnly, await Getter().HandleAsync(new GetTeamChatNotifyLevelQuery(_person), default));
        Assert.Equal(0, _settings.Count);
    }

    [Theory]
    [InlineData(TeamChatNotifyLevel.Muted)]
    [InlineData(TeamChatNotifyLevel.All)]
    public async Task AChoiceThatDiffers_IsStored_AndRead(TeamChatNotifyLevel level)
    {
        await Setter().HandleAsync(new SetTeamChatNotifyLevelCommand(_person, level), default);

        Assert.Equal(level, await Getter().HandleAsync(new GetTeamChatNotifyLevelQuery(_person), default));
        Assert.Equal(1, _settings.Count);
    }

    [Fact]
    public async Task ChoosingTheDefault_WithNoRow_StoresNothing()
    {
        await Setter().HandleAsync(new SetTeamChatNotifyLevelCommand(_person, TeamChatNotifyLevel.MentionsOnly), default);

        Assert.Equal(0, _settings.Count);
        Assert.Equal(0, _settings.Saves);
    }

    [Fact]
    public async Task ChangingBackToTheDefault_UpdatesTheRow_NeverAddsASecond()
    {
        await Setter().HandleAsync(new SetTeamChatNotifyLevelCommand(_person, TeamChatNotifyLevel.All), default);
        _clock.Advance(TimeSpan.FromMinutes(1));

        await Setter().HandleAsync(new SetTeamChatNotifyLevelCommand(_person, TeamChatNotifyLevel.MentionsOnly), default);

        Assert.Equal(1, _settings.Count);
        Assert.Equal(TeamChatNotifyLevel.MentionsOnly, await Getter().HandleAsync(new GetTeamChatNotifyLevelQuery(_person), default));
    }

    [Fact]
    public async Task OnePersonsChoice_IsNotAnothers()
    {
        var other = PlatformActorId.New();
        await Setter().HandleAsync(new SetTeamChatNotifyLevelCommand(_person, TeamChatNotifyLevel.Muted), default);

        Assert.Equal(TeamChatNotifyLevel.MentionsOnly, await Getter().HandleAsync(new GetTeamChatNotifyLevelQuery(other), default));
    }

    private sealed class FakeSettings : ITeamChatSettingRepository
    {
        private readonly Dictionary<PlatformActorId, TeamChatNotificationSetting> _rows = [];
        private readonly List<TeamChatNotificationSetting> _pending = [];

        public int Count => _rows.Count;
        public int Saves { get; private set; }

        public Task<TeamChatNotificationSetting?> FindAsync(PlatformActorId person, CancellationToken cancellationToken) =>
            Task.FromResult(_rows.GetValueOrDefault(person));

        public Task AddAsync(TeamChatNotificationSetting setting, CancellationToken cancellationToken)
        {
            _pending.Add(setting);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyDictionary<PlatformActorId, TeamChatNotifyLevel>> LevelsOfAsync(IReadOnlyCollection<PlatformActorId> people, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<PlatformActorId, TeamChatNotifyLevel>>(
                people.Distinct().ToDictionary(p => p, p => _rows.TryGetValue(p, out var s) ? s.Level : TeamChatNotificationSetting.Default));

        public Task<int> RemoveOfAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(_rows.Remove(person) ? 1 : 0);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saves++;
            foreach (var s in _pending)
                _rows[s.ActorId] = s;
            _pending.Clear();
            return Task.CompletedTask;
        }
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
