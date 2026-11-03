// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.LiveSignals;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9400 (DEC-397) — a post in a team chat tells the space's screens, every leader's own screen and the author's other devices WHICH chat changed, and nothing else.
public sealed class TeamMessagePostedSignalHandlerTests
{
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Author = PlatformActorId.New();
    private static readonly PlatformActorId Owner = PlatformActorId.New();
    private static readonly PlatformActorId LeaderOne = PlatformActorId.New();
    private static readonly PlatformActorId LeaderTwo = PlatformActorId.New();
    private static readonly PlatformActorId Stranger = PlatformActorId.New();
    private static readonly TeamConversationId Chat = TeamConversationId.New();
    private static readonly DateTimeOffset Noon = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly LiveSignalBroker _broker = new(NullLogger<LiveSignalBroker>.Instance);
    private readonly List<(LiveSignalScope Scope, LiveSignal Signal)> _heard = [];

    private void Listen(LiveSignalScope scope) => _broker.Subscribe(scope, s => { _heard.Add((scope, s)); return Task.CompletedTask; });

    private TeamMessagePostedSignalHandler Handler(params PlatformActorId[] leaders) =>
        new(_broker, new FixedAuthority(Owner), [new FixedLeaders(leaders)], NullLogger<TeamMessagePostedSignalHandler>.Instance);

    private static OutboxMessage Posted() => OutboxMessage.For(
        null,
        typeof(TeamMessagePosted).FullName!,
        JsonSerializer.Serialize(new TeamMessagePosted(Chat, MessageId.New(), Space, Author, false, Noon)),
        Noon);

    [Fact]
    public void ItReadsTheEventThatSaysATeamMessageWasPosted() =>
        Assert.Equal("FlowOS.Modules.Conversations.Domain.Events.TeamMessagePosted", Handler().EventType);

    [Fact]
    public async Task TheOwner_EveryLeader_AndTheAuthorHear_WithOnlyTheChatId_AndTheTenantScopeAndAStrangerHearNothing()
    {
        foreach (var scope in new[] { LiveSignalScope.ForTenant(Space), LiveSignalScope.ForActor(Owner), LiveSignalScope.ForActor(LeaderOne), LiveSignalScope.ForActor(LeaderTwo), LiveSignalScope.ForActor(Author), LiveSignalScope.ForActor(Stranger) })
            Listen(scope);

        await Handler(LeaderOne, LeaderTwo).HandleAsync(Posted(), default);

        Assert.Equal(4, _heard.Count);   // the owner, two leaders, the author
        Assert.DoesNotContain(_heard, h => h.Scope == LiveSignalScope.ForTenant(Space));   // a student of the studio would hear it (INV-PRIV-003)
        Assert.All(_heard, h => Assert.Equal(new LiveSignal(LiveSignalKind.ConversationMessage, Chat.Value), h.Signal));
        Assert.DoesNotContain(_heard, h => h.Scope == LiveSignalScope.ForActor(Stranger));
    }

    [Fact]
    public async Task AnAuthorWhoIsAlsoALeader_IsSignalledOnce()
    {
        Listen(LiveSignalScope.ForActor(Author));

        await Handler(Author).HandleAsync(Posted(), default);

        Assert.Single(_heard);
    }

    [Fact]
    public async Task AFailingSource_NeverThrows()
    {
        var handler = new TeamMessagePostedSignalHandler(_broker, new FixedAuthority(Owner), [new ThrowingLeaders()], NullLogger<TeamMessagePostedSignalHandler>.Instance);

        await handler.HandleAsync(Posted(), default);
    }

    private sealed class FixedAuthority(PlatformActorId owner) : ISpaceAuthority
    {
        public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken) => Task.FromResult(actor == owner);

        public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PlatformActorId>>([owner]);

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TenantId>>([]);
    }

    private sealed class FixedLeaders(PlatformActorId[] leaders) : ISpaceTeamMembers
    {
        public Task<bool> IsLeaderAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(leaders.Contains(person));

        public Task<IReadOnlyList<PlatformActorId>> GetLeadersAsync(TenantId space, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PlatformActorId>>(leaders);

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TenantId>>([]);
    }

    private sealed class ThrowingLeaders : ISpaceTeamMembers
    {
        public Task<bool> IsLeaderAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken) => throw new InvalidOperationException("boom");

        public Task<IReadOnlyList<PlatformActorId>> GetLeadersAsync(TenantId space, CancellationToken cancellationToken) => throw new InvalidOperationException("boom");

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId person, CancellationToken cancellationToken) => throw new InvalidOperationException("boom");
    }
}
