using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Application.Queries;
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

// #9400 (DEC-397 item 6, owner 2026-11-03) — the team chat is silent and speaks only to a person the author MENTIONED. Fed the event exactly as the outbox stores it. Held: a mentioned member
// with a device is pushed; an unmentioned member never is; the author never is; a person who is no longer a member is not; no device means no row; a replay collapses to one row; the tag is the
// chat and the correlation the message; an event stored before the field existed pushes nobody.
public sealed class TeamMentionPushHandlerTests
{
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Author = PlatformActorId.New();
    private static readonly PlatformActorId Owner = PlatformActorId.New();
    private static readonly PlatformActorId Maria = PlatformActorId.New();
    private static readonly PlatformActorId Olena = PlatformActorId.New();
    private static readonly PlatformActorId Left = PlatformActorId.New();
    private static readonly DateTimeOffset At = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private const TeamChatNotifyLevel TeamChatNotificationSettingDefault = FlowOS.Modules.Conversations.Domain.Aggregates.TeamChatNotificationSetting.Default;

    private sealed record Row(string RecipientRef, string TemplateKey, string CorrelationKey, NotificationChannel Channel, TenantId TenantId, IReadOnlyDictionary<string, string> Parameters);

    private readonly List<Row> _rows = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<PlatformActorId> _withDevice = [Owner, Maria, Olena, Left, Author];
    private readonly Dictionary<PlatformActorId, TeamChatNotifyLevel> _levels = [];

    private TeamMentionPushHandler Handler()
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

        var authority = Substitute.For<ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(ci => Task.FromResult(ci.ArgAt<PlatformActorId>(0) == Owner));
        var leaders = Substitute.For<ISpaceTeamMembers>();
        leaders.IsLeaderAsync(Arg.Any<TenantId>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(ci.ArgAt<PlatformActorId>(1) == Maria || ci.ArgAt<PlatformActorId>(1) == Olena || ci.ArgAt<PlatformActorId>(1) == Author));

        var settings = Substitute.For<ITeamChatSettingRepository>();
        settings.LevelsOfAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IReadOnlyDictionary<PlatformActorId, TeamChatNotifyLevel>>(
                ci.ArgAt<IReadOnlyCollection<PlatformActorId>>(0).Distinct().ToDictionary(p => p, p => _levels.TryGetValue(p, out var level) ? level : TeamChatNotificationSettingDefault)));

        return new TeamMentionPushHandler(request, devices, settings, authority, [leaders], NullLogger<TeamMentionPushHandler>.Instance);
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
    public async Task AMentionedMemberWithADevice_IsPushedOnWebPush_WithTheChatAsTagAndRoute_AndTheMessageAsCorrelation()
    {
        var chat = TeamConversationId.New();
        var message = MessageId.New();

        await Handler().HandleAsync(Posted(chat, message, Maria), default);

        var row = Assert.Single(_rows);
        Assert.Equal(RecipientRef.ForActor(Maria.Value).ToString(), row.RecipientRef);
        Assert.Equal(("conversations.team_mention", NotificationChannel.WebPush, TenantId.Platform), (row.TemplateKey, row.Channel, row.TenantId));
        Assert.Equal(message.Value.ToString(), row.CorrelationKey);
        Assert.Equal(chat.Value.ToString(), row.Parameters[NotificationParameterKeys.ActionItemTag]);
        Assert.Equal($"/me/messages/c/{chat.Value}", row.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task AMessageThatMentionsNobody_PushesNobody_EvenThoughEveryMemberHasADevice()
    {
        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New()), default);

        Assert.Empty(_rows);
    }

    [Fact]
    public async Task OnlyTheMentioned_AreTold_NotTheRestOfTheTeam()
    {
        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New(), Maria, Owner), default);

        Assert.Equal(
            new[] { RecipientRef.ForActor(Maria.Value).ToString(), RecipientRef.ForActor(Owner.Value).ToString() }.Order(),
            _rows.Select(r => r.RecipientRef).Order());
    }

    [Fact]
    public async Task TheAuthor_IsNeverPushed_EvenIfNamedInTheEvent()
    {
        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New(), Author, Maria), default);

        Assert.Equal(RecipientRef.ForActor(Maria.Value).ToString(), Assert.Single(_rows).RecipientRef);
    }

    [Fact]
    public async Task APersonWhoIsNoLongerAMember_IsNotPushed_ForAChatTheyCanNoLongerOpen()
    {
        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New(), Left, Maria), default);

        Assert.Equal(RecipientRef.ForActor(Maria.Value).ToString(), Assert.Single(_rows).RecipientRef);
    }

    [Fact]
    public async Task APersonWithNoDevice_GetsNoRow()
    {
        _withDevice.Remove(Maria);

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New(), Maria), default);

        Assert.Empty(_rows);
    }

    [Fact]
    public async Task AReplayOfTheSameMessage_CollapsesToOneRow_AndASecondMessageOfTheChatIsNotRefused()
    {
        var chat = TeamConversationId.New();
        var handler = Handler();
        var first = Posted(chat, MessageId.New(), Maria);

        await handler.HandleAsync(first, default);
        await handler.HandleAsync(first, default);
        await handler.HandleAsync(Posted(chat, MessageId.New(), Maria), default);

        Assert.Equal(2, _rows.Count);
        Assert.Single(_rows.Select(r => r.Parameters[NotificationParameterKeys.ActionItemTag]).Distinct());
    }

    // An outbox row written before the field existed has no «Mentions»: it reads as null, which is nobody — not an error that would jam the drain.
    [Fact]
    public async Task AnEventStoredBeforeTheFieldExisted_PushesNobody_AndDoesNotThrow()
    {
        var oldPayload = JsonSerializer.Serialize(new { ConversationId = new { Value = Guid.NewGuid() }, MessageId = new { Value = Guid.NewGuid() }, TenantId = new { Value = Space.Value }, Author = new { Value = Author.Value }, OnBehalfOfSpace = false, OccurredAtUtc = At });

        await Handler().HandleAsync(OutboxMessage.For(null, typeof(TeamMessagePosted).FullName!, oldPayload, At), default);

        Assert.Empty(_rows);
    }
    // Board NotifSettingsTeam: «без звуку» is silence — not even a mention pushes. «лише згадки» (the default) and «усі» both get the mention, as ONE push.
    [Fact]
    public async Task APersonWhoChoseNoSound_IsNotPushedEvenWhenMentioned_ButTheOtherMentionedIs()
    {
        _levels[Maria] = TeamChatNotifyLevel.Muted;

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New(), Maria, Olena), default);

        Assert.Equal(RecipientRef.ForActor(Olena.Value).ToString(), Assert.Single(_rows).RecipientRef);
    }

    [Theory]
    [InlineData(TeamChatNotifyLevel.MentionsOnly)]
    [InlineData(TeamChatNotifyLevel.All)]
    public async Task APersonWhoChoseMentionsOnlyOrAll_IsPushedOnceForAMention(TeamChatNotifyLevel level)
    {
        _levels[Maria] = level;

        await Handler().HandleAsync(Posted(TeamConversationId.New(), MessageId.New(), Maria), default);

        Assert.Single(_rows);
    }
}
