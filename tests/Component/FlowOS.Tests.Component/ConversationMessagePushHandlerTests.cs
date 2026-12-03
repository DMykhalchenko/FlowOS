using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #9400 (owner ruling 2026-11-03) — a push on every personal message. Fed the event exactly as the outbox stores it. What is held: the person
// written to is pushed, a space's owner and administrators are pushed for a message to the space, the author never is, a person with no device
// gets no row, a replay collapses to one row, and the tag is the CONVERSATION while the correlation is the MESSAGE (so a second message is not
// refused and the newer push replaces the older on the device).
public sealed class ConversationMessagePushHandlerTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private static readonly PlatformActorId Owner = PlatformActorId.New();
    private static readonly PlatformActorId Admin = PlatformActorId.New();
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset At = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private sealed record Row(string RecipientRef, string TemplateKey, string CorrelationKey, NotificationChannel Channel, TenantId TenantId, IReadOnlyDictionary<string, string> Parameters);

    private readonly List<Row> _rows = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<PlatformActorId> _withDevice = [];
    private readonly ISpaceAuthority _spaces = Substitute.For<ISpaceAuthority>();
    private readonly IMessagePushContent _content = Substitute.For<IMessagePushContent>();

    private ConversationMessagePushHandler Handler()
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
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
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

        return new ConversationMessagePushHandler(request, devices, _spaces, _content, NullLogger<ConversationMessagePushHandler>.Instance);
    }

    private static OutboxMessage Sent(
        ConversationId conversation, MessageId message, PlatformActorId author, ConversationParty onBehalfOf, ConversationParty recipient,
        MessageKind kind = MessageKind.Regular) =>
        OutboxMessage.For(
            null,
            typeof(MessageSent).FullName!,
            JsonSerializer.Serialize(new MessageSent(conversation, message, author, onBehalfOf, recipient, At, Kind: kind)),
            At);

    // D52-X60: the founder's welcome is read when the person opens «Підтримка FlowOS»; it wakes no device. The ordinary message of the same
    // founder to the same person, in the same run, is pushed — so the empty half is not an empty handler.
    [Theory]
    [InlineData(MessageKind.WelcomeStudent)]
    [InlineData(MessageKind.WelcomeTeaching)]
    public async Task TheFoundersWelcome_IsPushedToNobody_WhileAnOrdinaryMessageOfTheFounderIs(MessageKind welcome)
    {
        _withDevice.Add(Student);
        var conversation = ConversationId.New();
        var ordinary = MessageId.New();
        var handler = Handler();

        await handler.HandleAsync(Sent(conversation, MessageId.New(), Teacher, ConversationParty.Platform, ConversationParty.Person(Student), welcome), default);
        await handler.HandleAsync(Sent(conversation, ordinary, Teacher, ConversationParty.Platform, ConversationParty.Person(Student)), default);

        Assert.Equal(ordinary.Value.ToString(), Assert.Single(_rows).CorrelationKey);
    }

    [Fact]
    public void ItReadsTheEventThatSaysAMessageWasSent() =>
        Assert.Equal("FlowOS.Modules.Conversations.Domain.Events.MessageSent", Handler().EventType);

    [Fact]
    public async Task APersonWithADevice_IsPushedOnWebPush_UnderThePlatformTenant_WithTheConversationAsTheTagAndTheRoute()
    {
        _withDevice.Add(Student);
        var conversation = ConversationId.New();
        var message = MessageId.New();

        await Handler().HandleAsync(Sent(conversation, message, Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);

        var row = Assert.Single(_rows);
        Assert.Equal(RecipientRef.ForActor(Student.Value).ToString(), row.RecipientRef);
        Assert.Equal(("conversations.message_received", NotificationChannel.WebPush, TenantId.Platform), (row.TemplateKey, row.Channel, row.TenantId));
        Assert.Equal(message.Value.ToString(), row.CorrelationKey);
        Assert.Equal(conversation.Value.ToString(), row.Parameters[NotificationParameterKeys.ActionItemTag]);
        Assert.Equal($"/me/messages/c/{conversation.Value}", row.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    // DEC-425: the platform is no person to push to, even when somebody registered a device on its constant id; a message TO the person from the platform is pushed.
    [Fact]
    public async Task AMessageToThePlatform_IsPushedToNobody_EvenWithADeviceOnItsId()
    {
        _withDevice.Add(new PlatformActorId(ConversationParty.PlatformId));

        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Student, ConversationParty.Person(Student), ConversationParty.Platform), default);

        Assert.Empty(_rows);
    }

    [Fact]
    public async Task AMessageFromThePlatform_IsPushedToThePersonItIsWrittenTo()
    {
        _withDevice.Add(Student);

        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Teacher, ConversationParty.Platform, ConversationParty.Person(Student)), default);

        Assert.Equal(RecipientRef.ForActor(Student.Value).ToString(), Assert.Single(_rows).RecipientRef);
    }

    [Fact]
    public async Task APersonWithNoDevice_GetsNoRow()
    {
        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);

        Assert.Empty(_rows);
    }

    [Fact]
    public async Task ASecondMessageOfTheSameConversation_IsNotRefused_AndSharesTheTag()
    {
        _withDevice.Add(Student);
        var conversation = ConversationId.New();
        var handler = Handler();

        await handler.HandleAsync(Sent(conversation, MessageId.New(), Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);
        await handler.HandleAsync(Sent(conversation, MessageId.New(), Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);

        Assert.Equal(2, _rows.Count);
        Assert.Single(_rows.Select(r => r.Parameters[NotificationParameterKeys.ActionItemTag]).Distinct());
    }

    [Fact]
    public async Task AReplayOfTheSameMessage_CollapsesToOneRow()
    {
        _withDevice.Add(Student);
        var handler = Handler();
        var replayed = Sent(ConversationId.New(), MessageId.New(), Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student));

        await handler.HandleAsync(replayed, default);
        await handler.HandleAsync(replayed, default);

        Assert.Single(_rows);
    }

    // A message TO a space reaches the people who read the space's conversations — its owner and administrators (DEC-257) — each once.
    [Fact]
    public async Task ToASpace_EveryOwnerAndAdministratorWithADeviceIsPushed()
    {
        _withDevice.Add(Owner);
        _withDevice.Add(Admin);
        _spaces.GetOwnersAndAdminsAsync(Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PlatformActorId>>([Owner, Admin, Admin]));

        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Teacher, ConversationParty.Person(Teacher), ConversationParty.Space(Studio)), default);

        Assert.Equal(
            new[] { RecipientRef.ForActor(Owner.Value).ToString(), RecipientRef.ForActor(Admin.Value).ToString() }.Order(),
            _rows.Select(r => r.RecipientRef).Order());
    }

    // The author is never pushed about their own message — including an administrator who wrote it FOR the space and is also on its roster.
    [Fact]
    public async Task TheAuthorIsNeverPushed_EvenWhenOnTheSpacesRoster()
    {
        _withDevice.Add(Owner);
        _withDevice.Add(Admin);
        _spaces.GetOwnersAndAdminsAsync(Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PlatformActorId>>([Owner, Admin]));

        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Owner, ConversationParty.Space(Studio), ConversationParty.Space(Studio)), default);

        Assert.Equal(RecipientRef.ForActor(Admin.Value).ToString(), Assert.Single(_rows).RecipientRef);
    }

    [Fact]
    public async Task APushNeverCarriesTheTextOrAName()
    {
        _withDevice.Add(Student);

        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);

        Assert.Equal(
            [NotificationParameterKeys.ActionItemTag, NotificationParameterKeys.TargetRoute],
            Assert.Single(_rows).Parameters.Keys.Order());
    }
    // The shared template registry is read through the REAL resource files: the push has a title and a line in both cultures, and neither names
    // a person or carries the text (ADR-0026) — a missing resource would throw `notification.email_template_missing` in the dispatcher instead.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void TheKeyResolvesATitleAndALine_InEitherCulture_WithNoNameAndNoText(string culture)
    {
        var resolver = new EmailTemplateResolver(
            new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance)),
            NullLogger<EmailTemplateResolver>.Instance);
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            var (title, body) = resolver.Resolve(ConversationMessagePushHandler.Key);

            Assert.False(string.IsNullOrWhiteSpace(title));
            Assert.False(string.IsNullOrWhiteSpace(body));
            Assert.DoesNotContain("{", title + body);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
    // D52-X30 (#11384): the push says who writes and what. The handler asks the read side once and puts the answer on the row; the template is not consulted for those two lines.
    [Fact]
    public async Task WhenTheTextCanBeRead_TheRowCarriesTheSenderAsTitleAndTheStartOfTheTextAsLine()
    {
        _withDevice.Add(Student);
        _content.ForMessageAsync(Arg.Any<MessageSent>(), Arg.Any<CancellationToken>())
            .Returns(new MessagePushText("Марія · Простір Дихання", "Завтра о 19:00 зал відкритий"));

        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Teacher, ConversationParty.Space(Studio), ConversationParty.Person(Student)), default);

        var row = Assert.Single(_rows);
        Assert.Equal("Марія · Простір Дихання", row.Parameters[NotificationParameterKeys.PushTitle]);
        Assert.Equal("Завтра о 19:00 зал відкритий", row.Parameters[NotificationParameterKeys.PushBody]);
    }

    [Fact]
    public async Task WhenTheTextCannotBeRead_ThePushIsNotLost_ItGoesByItsTemplate()
    {
        _withDevice.Add(Student);

        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Teacher, ConversationParty.Person(Teacher), ConversationParty.Person(Student)), default);

        var row = Assert.Single(_rows);
        Assert.DoesNotContain(NotificationParameterKeys.PushTitle, row.Parameters.Keys);
        Assert.DoesNotContain(NotificationParameterKeys.PushBody, row.Parameters.Keys);
    }

    [Fact]
    public async Task TheTextIsReadOnce_ForAllTheOwnersAndAdministratorsOfASpace()
    {
        _withDevice.Add(Owner);
        _withDevice.Add(Admin);
        _spaces.GetOwnersAndAdminsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([Owner, Admin]);
        _content.ForMessageAsync(Arg.Any<MessageSent>(), Arg.Any<CancellationToken>()).Returns(new MessagePushText("Олена", "Привіт"));

        await Handler().HandleAsync(
            Sent(ConversationId.New(), MessageId.New(), Student, ConversationParty.Person(Student), ConversationParty.Space(Studio)), default);

        Assert.Equal(2, _rows.Count);
        Assert.All(_rows, r => Assert.Equal("Олена", r.Parameters[NotificationParameterKeys.PushTitle]));
        await _content.Received(1).ForMessageAsync(Arg.Any<MessageSent>(), Arg.Any<CancellationToken>());
    }
}
