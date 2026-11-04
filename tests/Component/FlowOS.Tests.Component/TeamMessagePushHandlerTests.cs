using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #9400 (DEC-397 item 6, board NotifSettingsTeam) — the team chat speaks for EVERY message only to a member who chose «усі». Held: «усі» is pushed, the default («лише згадки») and «без звуку» are not; the
// author never; a person the author MENTIONED is left to the mention push (one push, not two); a person who is no longer a member is not; no device → no row; a replay collapses to one row.
public sealed class TeamMessagePushHandlerTests
{
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Author = PlatformActorId.New();
    private static readonly PlatformActorId Owner = PlatformActorId.New();
    private static readonly PlatformActorId Maria = PlatformActorId.New();
    private static readonly PlatformActorId Olena = PlatformActorId.New();
    private static readonly PlatformActorId Stranger = PlatformActorId.New();
    private static readonly DateTimeOffset At = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private sealed record Row(string RecipientRef, string TemplateKey, string CorrelationKey, NotificationChannel Channel, TenantId TenantId, IReadOnlyDictionary<string, string> Parameters);

    private readonly List<Row> _rows = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<PlatformActorId> _withDevice = [Owner, Maria, Olena, Author, Stranger];
    private readonly Dictionary<PlatformActorId, TeamChatNotifyLevel> _levels = [];

    private TeamMessagePushHandler Handler()
    {
        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var n = ci.ArgAt<NotificationRequest>(0);
                var accepted = _seen.Add($"{n.TenantId}|{n.RecipientRef}|{n.CorrelationKey}|{n.Channel}|{n.TemplateKey}");
                if (accepted)
                    _rows.Add(new Row(n.RecipientRef, n.TemplateKey, n.CorrelationKey, n.Channel, n.TenantId, n.Parameters));
                return Task.FromResult(accepted);
            });

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var devices = Substitute.For<IPushSubscriptionRepository>();
        devices.GetByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IReadOnlyList<PushSubscription>>(
                _withDevice.Contains(ci.ArgAt<PlatformActorId>(0))
                    ? [PushSubscription.Register(ci.ArgAt<PlatformActorId>(0), "https://push.example.com/x", "p", "a", null, At)]
                    : []));

        var settings = Substitute.For<ITeamChatSettingRepository>();
        settings.LevelsOfAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IReadOnlyDictionary<PlatformActorId, TeamChatNotifyLevel>>(
                ci.ArgAt<IReadOnlyCollection<PlatformActorId>>(0).Distinct().ToDictionary(p => p, p => _levels.TryGetValue(p, out var level) ? level : TeamChatNotificationSetting.Default)));

        var authority = Substitute.For<ISpaceAuthority>();
        authority.GetOwnersAndAdminsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PlatformActorId>>([Owner]));
        var leaders = Substitute.For<ISpaceTeamMembers>();
        leaders.GetLeadersAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PlatformActorId>>([Maria, Olena, Author]));

        return new TeamMessagePushHandler(request, devices, settings, authority, [leaders], NullLogger<TeamMessagePushHandler>.Instance);
    }

    private static OutboxMessage Posted(TeamConversationId chat, MessageId message, params PlatformActorId[] mentions) => OutboxMessage.For(
        null,
        typeof(TeamMessagePosted).FullName!,
        JsonSerializer.Serialize(new TeamMessagePosted(chat, message, Space, Author, false, At, mentions)),
        At);

    [Fact]
    public void ItReadsTheEventThatSaysATeamMessageWasPosted() =>
        Assert.Equal("FlowOS.Modules.Conversations.Domain.Events.TeamMessagePosted", Handler().EventType);

    [Fact]
    public async Task APersonWhoChoseAll_IsPushedOnWebPush_WithTheChatAsTagAndRoute_AndTheMessageAsCorrelation()
    {
        _levels[Maria] = TeamChatNotifyLevel.All;
        var chat = TeamConversationId.New();
        var message = MessageId.New();

        await Handler().HandleAsync(Posted(chat, message), default);

        var row = Assert.Single(_rows);
        Assert.Equal(RecipientRef.ForActor(Maria.Value).ToString(), row.RecipientRef);
        Assert.Equal(("conversations.team_message", NotificationChannel.WebPush, TenantId.Platform), (row.TemplateKey, row.Channel, row.TenantId));
        Assert.Equal(message.Value.ToString(), row.CorrelationKey);
        Assert.Equal(chat.Value.ToString(), row.Parameters[NotificationParameterKeys.ActionItemTag]);
        Assert.Equal($"/me/messages/c/{chat.Value}", row.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task TheDefault_AndNoSound_PushNobody_EvenThoughEveryMemberHasADevice()
    {
        _levels[Olena] = TeamChatNotifyLevel.Muted;

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New()), default);

        Assert.Empty(_rows);
    }

    [Fact]
    public async Task OnlyThoseWhoChoseAll_AreTold_OwnersAndLeadersAlike()
    {
        _levels[Maria] = TeamChatNotifyLevel.All;
        _levels[Owner] = TeamChatNotifyLevel.All;

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New()), default);

        Assert.Equal(
            new[] { RecipientRef.ForActor(Maria.Value).ToString(), RecipientRef.ForActor(Owner.Value).ToString() }.Order(),
            _rows.Select(r => r.RecipientRef).Order());
    }

    [Fact]
    public async Task TheAuthor_IsNeverPushed_EvenWhenTheyChoseAll()
    {
        _levels[Author] = TeamChatNotifyLevel.All;

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New()), default);

        Assert.Empty(_rows);
    }

    // One push, not two: a mentioned person is the mention push's.
    [Fact]
    public async Task AMentionedPerson_IsLeftToTheMentionPush_EvenWhenTheyChoseAll()
    {
        _levels[Maria] = TeamChatNotifyLevel.All;
        _levels[Olena] = TeamChatNotifyLevel.All;

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New(), Maria), default);

        Assert.Equal(RecipientRef.ForActor(Olena.Value).ToString(), Assert.Single(_rows).RecipientRef);
    }

    [Fact]
    public async Task APersonWhoIsNotAMember_IsNotPushed_EvenWithAnAllSettingOnFile()
    {
        _levels[Stranger] = TeamChatNotifyLevel.All;

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New()), default);

        Assert.Empty(_rows);
    }

    [Fact]
    public async Task APersonWithNoDevice_GetsNoRow()
    {
        _levels[Maria] = TeamChatNotifyLevel.All;
        _withDevice.Remove(Maria);

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New()), default);

        Assert.Empty(_rows);
    }

    [Fact]
    public async Task AReplayOfTheSameMessage_CollapsesToOneRow()
    {
        _levels[Maria] = TeamChatNotifyLevel.All;
        var handler = Handler();
        var replayed = Posted(TeamConversationId.New(), MessageId.New());

        await handler.HandleAsync(replayed, default);
        await handler.HandleAsync(replayed, default);

        Assert.Single(_rows);
    }
}
