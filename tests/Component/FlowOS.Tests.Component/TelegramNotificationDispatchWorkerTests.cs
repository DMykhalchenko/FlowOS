using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Components;
using FlowOS.Web.Notifications;
using FlowOS.Web.Telegram;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using NSubstitute;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #1892: TelegramNotificationDispatchWorker.ProcessOneAsync per-item branching
// (recipient resolution, send outcome -> MarkSent/MarkFailed).
public sealed class TelegramNotificationDispatchWorkerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static NotificationRequest MakeRequest(string recipientRef) =>
        NotificationRequest.Create(Tenant, NotificationChannel.Telegram, "attendance.present", recipientRef, "corr-1", true, false);

    // DEC-338 (#7627) — the booking confirmation offers its cancel; its correlation key is the booking id. Any other template, or a key that is no id, offers none.
    [Fact]
    public void ABookingConfirmation_OffersItsCancelButton_WithTheBookingId()
    {
        var bookingId = Guid.NewGuid();
        var notification = NotificationRequest.Create(Tenant, NotificationChannel.Telegram, "booking.confirmed", "client:x", bookingId.ToString(), true, false);

        var button = Assert.Single(TelegramNotificationDispatchWorker.ButtonsFor(notification)!);

        Assert.Equal($"booking:cancel:{bookingId}", button.CallbackData);
        Assert.Equal(TelegramTemplateKeys.ButtonCancelBooking, button.LabelKey);
    }

    [Fact]
    public void APromotedNotice_OffersTakeTheSeat_AndTheRouteWhenThereIsAnAddress()
    {
        var entryId = Guid.NewGuid();
        var parameters = new Dictionary<string, string> { [TelegramNotificationDispatchWorker.RouteUrlParameter] = "https://www.google.com/maps/search/?api=1&query=x" };
        var notification = NotificationRequest.Create(Tenant, NotificationChannel.Telegram, TelegramTemplateKeys.WaitlistPromoted, "client:x", entryId.ToString(), true, false, parameters: parameters);

        var buttons = TelegramNotificationDispatchWorker.ButtonsFor(notification)!;

        Assert.Equal([$"waitlist:take:{entryId}", null], buttons.Select(b => b.CallbackData));
        Assert.Equal("https://www.google.com/maps/search/?api=1&query=x", buttons[1].Url);
        Assert.Equal([TelegramTemplateKeys.ButtonTakeSeat, TelegramTemplateKeys.ButtonRoute], buttons.Select(b => b.LabelKey));
    }

    [Fact]
    public void APromotedNotice_WithNoAddress_OffersOnlyTheSeat()
    {
        var notification = NotificationRequest.Create(Tenant, NotificationChannel.Telegram, TelegramTemplateKeys.WaitlistPromoted, "client:x", Guid.NewGuid().ToString(), true, false);

        var button = Assert.Single(TelegramNotificationDispatchWorker.ButtonsFor(notification)!);

        Assert.StartsWith("waitlist:take:", button.CallbackData);
    }

    [Theory]
    [InlineData("attendance.present", "6f1b7c26-1d4e-4a39-9a44-0d5d2f3d6c11")]
    [InlineData("booking.confirmed", "corr-1")]
    public void AnythingElse_OffersNoButton(string templateKey, string correlationKey)
    {
        var notification = NotificationRequest.Create(Tenant, NotificationChannel.Telegram, templateKey, "client:x", correlationKey, true, false);

        Assert.Null(TelegramNotificationDispatchWorker.ButtonsFor(notification));
    }

    // #2671 — a `client:` ref now resolves THROUGH the CRM row to the person behind it, so the studio's
    // client must actually be linked to the actor the binding names.
    private static Client MakeClient() =>
        Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), $"{Guid.NewGuid():N}@example.com");

    // DEC-366 — a Telegram binding is a STUDIO's (its bot, its chat). A request with no studio has none: it is the «known person, no address on this
    // channel» case — Undeliverable, never a throw on the missing tenant. The control: the same person WITH a binding in a studio is delivered
    // (ProcessOneAsync_ResolvedRecipient_SendSucceeds_MarksSent below), so the answer here is the missing studio and not a worker that never sends.
    [Fact]
    public async Task ProcessOneAsync_ARequestWithNoStudio_IsUndeliverable_AndTheStudiosBindingIsNotConsulted()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var notification = NotificationRequest.Create(
            null, NotificationChannel.Telegram, "attendance.present", $"actor:{actor.Value}", "corr-studio-less", true, false);
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var binding = TelegramIdentityBinding.CreatePending(Tenant, telegramUserId: 111, telegramChatId: 999, displayName: null, languageCode: "uk");
        binding.Activate(actor);
        var sender = new FakeSender(new TelegramSendResult(true, "provider-msg-1"));

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(binding),
            new FakeClientRepository(),
            sender,
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            NullLogger.Instance,
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientHasNoAddress, notification.FailureCode);
        Assert.Null(notification.TenantIdOrNull);
    }

    [Fact]
    public async Task ProcessOneAsync_UnparseableRecipientRef_MarksFailedNotResolved_NoRetryConsumed()
    {
        var notification = MakeRequest("not-a-typed-ref");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(),
            new FakeClientRepository(),
            new FakeSender(new TelegramSendResult(true, "ignored")),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            NullLogger.Instance,
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientNotResolved, notification.FailureCode);
    }

    // #6412 — the person IS known; they simply have no Telegram binding. Undeliverable, not Failed:
    // nothing will ever retry it and nothing could.
    [Fact]
    public async Task ProcessOneAsync_NoActiveBinding_MarksUndeliverable()
    {
        var client = MakeClient();
        var notification = MakeRequest($"client:{client.Id.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(), // empty — no binding for this client's actor
            new FakeClientRepository(client),
            new FakeSender(new TelegramSendResult(true, "ignored")),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            NullLogger.Instance,
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientHasNoAddress, notification.FailureCode);
        Assert.False(notification.WillRetry);
    }

    [Fact]
    public async Task ProcessOneAsync_ResolvedRecipient_SendSucceeds_MarksSent()
    {
        var client = MakeClient();
        var notification = MakeRequest($"client:{client.Id.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);

        var binding = TelegramIdentityBinding.CreatePending(Tenant, telegramUserId: 111, telegramChatId: 999, displayName: null, languageCode: "uk");
        binding.Activate(client.LinkedActorId!.Value);

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(binding),
            new FakeClientRepository(client),
            new FakeSender(new TelegramSendResult(true, "provider-msg-1")),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            NullLogger.Instance,
            CancellationToken.None);

        Assert.True(result);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal("provider-msg-1", notification.ProviderMessageId);
    }

    [Fact]
    public async Task ProcessOneAsync_ResolvedRecipient_SendFails_MarksFailedDeliveryFailed()
    {
        var client = MakeClient();
        var notification = MakeRequest($"client:{client.Id.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);

        var binding = TelegramIdentityBinding.CreatePending(Tenant, telegramUserId: 111, telegramChatId: 999, displayName: null, languageCode: "uk");
        binding.Activate(client.LinkedActorId!.Value);

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(binding),
            new FakeClientRepository(client),
            new FakeSender(new TelegramSendResult(false, null)),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            NullLogger.Instance,
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, notification.FailureCode);
    }

    // AUD-NOTI-019 (#8691) — a sender that throws used to escape to the tick-level catch: the row stayed Requested and RetryCount never moved.
    // Control: ProcessOneAsync_ResolvedRecipient_SendSucceeds_MarksSent delivers through the same wiring.
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ThrowingSender(Exception exception) : INotificationSender
    {
        public Task<TelegramSendResult> SendAsync(
            TenantId tenantId, long chatId, string templateKey, string? userLocale, CancellationToken ct,
            IReadOnlyDictionary<string, string>? parameters = null, IReadOnlyList<TelegramButton>? buttons = null) => throw exception;
    }

    [Fact]
    public async Task ProcessOneAsync_UnmappedSenderException_MarksFailedWithAFixedCode_AndRetryCountReachesTheCeiling()
    {
        var client = MakeClient();
        var notification = MakeRequest($"client:{client.Id.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var binding = TelegramIdentityBinding.CreatePending(Tenant, telegramUserId: 111, telegramChatId: 999, displayName: null, languageCode: "uk");
        binding.Activate(client.LinkedActorId!.Value);
        var instant = new DateTimeOffset(2026, 10, 27, 9, 30, 0, TimeSpan.Zero);
        const int ceiling = 3;

        for (var attempt = 1; attempt <= ceiling; attempt++)
        {
            var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
                notification,
                new FakeBindingRepository(binding),
                new FakeClientRepository(client),
                new ThrowingSender(new HttpRequestException("api.telegram.org unreachable")),
                new MarkNotificationSentHandler(notifications),
                new MarkNotificationFailedHandler(notifications),
                new MarkNotificationUndeliverableHandler(notifications),
                NullLogger.Instance,
                CancellationToken.None,
                new FixedClock(instant));

            Assert.False(result);
            Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
            Assert.Equal(attempt, notification.RetryCount);
            Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, notification.FailureCode);
            Assert.Equal(attempt < ceiling, notification.WillRetry);
            Assert.Equal(instant, notification.FailedAtUtc);
        }
    }

    // #12203 — the person's own platform-bot binding, the Telegram they signed in with (D52-X63g).
    private static readonly DateTimeOffset BoundAt = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
    private const long PersonalChat = 777;

    private static PlatformTelegramBinding APlatformBinding(PlatformActorId actor)
        => PlatformTelegramBinding.IssueActiveForMerge(actor, telegramUserId: 555, telegramChatId: PersonalChat, BoundAt);

    private static PlatformTelegramRoute Platform(FakeBot bot, params PlatformTelegramBinding[] bindings)
    {
        var templates = Substitute.For<ITelegramMessageTemplateResolver>();
        templates.Resolve(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>?>())
            .Returns(call => $"text of {call.ArgAt<string>(0)}");
        return new PlatformTelegramRoute(new FakePlatformBindings(bindings), bot, templates);
    }

    private static Task<bool> DispatchAsync(
        NotificationRequest notification, FakeNotificationRepository notifications, FakeSender studioSender,
        PlatformTelegramRoute platform, TelegramIdentityBinding? studioBinding = null)
        => TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(studioBinding),
            new FakeClientRepository(),
            studioSender,
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            NullLogger.Instance,
            CancellationToken.None,
            platform: platform);

    private static async Task<(NotificationRequest Notification, FakeNotificationRepository Store)> AnActorRequest(PlatformActorId actor, TenantId? tenant)
    {
        var notification = NotificationRequest.Create(
            tenant, NotificationChannel.Telegram, "booking.confirmed", $"actor:{actor.Value}", $"corr-{Guid.NewGuid():N}", true, false);
        var store = new FakeNotificationRepository();
        await store.TryAddAsync(notification, CancellationToken.None);
        return (notification, store);
    }

    [Fact]
    public async Task ATelegramAccountWithNoContacts_GetsTheNoticeThroughItsOwnPlatformBotChat()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (notification, store) = await AnActorRequest(actor, Tenant);
        var bot = new FakeBot(configured: true);
        var studioSender = new FakeSender(new TelegramSendResult(true, "studio"));

        var sent = await DispatchAsync(notification, store, studioSender, Platform(bot, APlatformBinding(actor)));

        Assert.True(sent);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal([(PersonalChat, "text of booking.confirmed")], bot.Sent);
        Assert.False(studioSender.Called);
    }

    // #12495 — Telegram answers that the chat cannot be written to: the binding stops being a route and the row is the last attempt, not one of three.
    [Fact]
    public async Task AChatTelegramSaysIsGone_RevokesTheBinding_AndIsNotRetried()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (notification, store) = await AnActorRequest(actor, Tenant);
        var binding = APlatformBinding(actor);

        var sent = await DispatchAsync(notification, store, new FakeSender(new TelegramSendResult(true, "studio")), Platform(new FakeBot(configured: true, accepts: false, chatGone: true), binding));

        Assert.False(sent);
        Assert.False(binding.IsActive);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.False(notification.WillRetry);
    }

    [Fact]
    public async Task AFailureThatIsNotTheChatBeingGone_KeepsTheBinding()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (notification, store) = await AnActorRequest(actor, Tenant);
        var binding = APlatformBinding(actor);

        await DispatchAsync(notification, store, new FakeSender(new TelegramSendResult(true, "studio")), Platform(new FakeBot(configured: true, accepts: false), binding));

        Assert.True(binding.IsActive);
    }

    [Theory]
    [InlineData("Telegram Bot API error 400: Bad Request: chat not found", true)]
    [InlineData("Forbidden: bot was blocked by the user", true)]
    [InlineData("Forbidden: user is deactivated", true)]
    [InlineData("Too Many Requests: retry after 5", false)]
    [InlineData(null, false)]
    public void TheSenderReadsTelegramsFinalAnswers_AndNoOther(string? message, bool gone) =>
        Assert.Equal(gone, FlowOS.Web.Telegram.PlatformTelegramBotSender.IsChatGone(message));

    [Fact]
    public async Task ARequestWithNoStudio_ReachesThePersonsPlatformBotChat()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (notification, store) = await AnActorRequest(actor, tenant: null);
        var bot = new FakeBot(configured: true);

        var sent = await DispatchAsync(notification, store, new FakeSender(new TelegramSendResult(true, "studio")), Platform(bot, APlatformBinding(actor)));

        Assert.True(sent);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Single(bot.Sent);
    }

    [Fact]
    public async Task ATelegramAccountWithAStudioBinding_IsReachedByTheStudiosBot_NotThePlatformOne()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (notification, store) = await AnActorRequest(actor, Tenant);
        var studioBinding = TelegramIdentityBinding.CreatePending(Tenant, telegramUserId: 111, telegramChatId: 999, displayName: null, languageCode: "uk");
        studioBinding.Activate(actor);
        var bot = new FakeBot(configured: true);
        var studioSender = new FakeSender(new TelegramSendResult(true, "studio"));

        var sent = await DispatchAsync(notification, store, studioSender, Platform(bot, APlatformBinding(actor)), studioBinding);

        Assert.True(sent);
        Assert.True(studioSender.Called);
        Assert.Empty(bot.Sent);
    }

    [Fact]
    public async Task APhoneAccountWithNeitherBinding_IsUndeliverable_AndNothingIsSent()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (notification, store) = await AnActorRequest(actor, Tenant);
        var bot = new FakeBot(configured: true);
        var studioSender = new FakeSender(new TelegramSendResult(true, "studio"));

        var sent = await DispatchAsync(notification, store, studioSender, Platform(bot));

        Assert.False(sent);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientHasNoAddress, notification.FailureCode);
        Assert.Empty(bot.Sent);
        Assert.False(studioSender.Called);
    }

    [Fact]
    public async Task APlatformBotTheTelegramRejects_MarksTheRowFailed_ForARetry()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (notification, store) = await AnActorRequest(actor, Tenant);

        var sent = await DispatchAsync(notification, store, new FakeSender(new TelegramSendResult(true, "studio")),
            Platform(new FakeBot(configured: true, accepts: false), APlatformBinding(actor)));

        Assert.False(sent);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, notification.FailureCode);
        Assert.True(notification.WillRetry);
    }

    // #12203 — the request side and the dispatch worker answer «does Telegram reach this person» the same way for every
    // state of the person's platform binding and of the bot.
    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public async Task TheRequestSide_AndTheWorker_AgreeOnTelegram(bool bound, bool botConfigured, bool revoked)
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var binding = APlatformBinding(actor);
        if (revoked)
            binding.Revoke(BoundAt);
        var bindings = bound ? new[] { binding } : [];
        var bot = new FakeBot(botConfigured);
        var platform = Platform(bot, bindings);

        var reachability = new HostChannelReachability(
            new FakeBindingRepository(),
            Substitute.For<IMessengerIdentityBindingRepository>(),
            Substitute.For<IMessengerPageConnectionRepository>(),
            platformTelegramBindings: platform.Bindings,
            platformTelegramBot: bot);
        var requested = (await reachability.FilterAsync([NotificationChannel.Telegram], Tenant, actor, CancellationToken.None)).Count > 0;
        var (notification, store) = await AnActorRequest(actor, Tenant);
        var delivered = await DispatchAsync(notification, store, new FakeSender(new TelegramSendResult(true, "studio")), platform);

        Assert.Equal(delivered, requested);
        Assert.Equal(bound && botConfigured && !revoked, delivered);
    }

    private sealed class FakePlatformBindings(PlatformTelegramBinding[] bindings) : IPlatformTelegramBindingRepository
    {
        public Task AddAsync(PlatformTelegramBinding binding, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<PlatformTelegramBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PlatformTelegramBinding?> FindActiveByTelegramUserIdAsync(long telegramUserId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<PlatformTelegramBinding>> ListActiveByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>([.. bindings.Where(b => b.ActorId == actorId && b.IsActive)]);
        public Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(bindings.Any(b => b.ActorId == actorId && b.IsActive));
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeBot(bool configured, bool accepts = true, bool chatGone = false) : IPlatformTelegramBotSender
    {
        public List<(long ChatId, string Text)> Sent { get; } = [];

        public bool IsConfigured => configured;

        public Task<bool> SendAsync(long chatId, string text, CancellationToken cancellationToken)
        {
            if (accepts)
                Sent.Add((chatId, text));
            return Task.FromResult(accepts);
        }

        public Task<PlatformTelegramSendOutcome> SendReportingAsync(long chatId, string text, CancellationToken cancellationToken) =>
            chatGone
                ? Task.FromResult(PlatformTelegramSendOutcome.ChatGone)
                : SendAsync(chatId, text, cancellationToken).ContinueWith(t => t.Result ? PlatformTelegramSendOutcome.Sent : PlatformTelegramSendOutcome.Failed, cancellationToken);

        public Task<bool> SendRequestContactAsync(long chatId, string text, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeNotificationRepository : INotificationRepository
    {
        private readonly List<NotificationRequest> _store = [];

        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken ct) =>
            Task.FromResult(_store.FirstOrDefault(n => n.Id == id && n.TenantIdOrNull == tenantId));
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);

        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => n.TenantIdOrNull == tenantId)]);
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => n.Channel == channel)]);
        public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(0);
        public Task<bool> ExistsForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) =>
            Task.FromResult(false);
        public Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) =>
            Task.FromResult(false);
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => recipientRefs.Contains(n.RecipientRef))]);
        public Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => Task.FromResult(0);
        public Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => Task.FromResult(0);
        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct) { _store.Add(notification); return Task.FromResult(true); }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeBindingRepository(TelegramIdentityBinding? binding = null) : ITelegramIdentityBindingRepository
    {
        public Task<TelegramIdentityBinding?> FindAsync(TenantId tenantId, long telegramUserId, CancellationToken ct) =>
            Task.FromResult(binding is not null && binding.TenantId == tenantId && binding.TelegramUserId == telegramUserId ? binding : null);
        public Task<TelegramIdentityBinding?> FindActiveByActorIdAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct) =>
            Task.FromResult(binding is not null && binding.TenantId == tenantId && binding.ActorId == actorId
                && binding.Status == TelegramBindingStatus.Active ? binding : null);
        public Task AddAsync(TelegramIdentityBinding b, CancellationToken ct) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeClientRepository(Client? client = null) : IClientRepository
    {
        public Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken ct) =>
            Task.FromResult(client is not null && client.Id == id && client.TenantId == tenantId ? client : null);

        public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken)
            => throw new NotImplementedException();

        public Task<IReadOnlyList<Client>> GetByLinkedActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string normalizedPhone, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ClientId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Client c, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    // #10533 — the confirmation of a person with a bound chat carries their personal link; it is minted at sending and is not in the row.
    [Theory]
    [InlineData("booking.confirmed", true)]
    [InlineData("attendance.present", false)]
    public async Task OnlyTheBookingConfirmation_CarriesThePersonalLink(string template, bool carries)
    {
        var client = MakeClient();
        var notification = NotificationRequest.Create(Tenant, NotificationChannel.Telegram, template, $"client:{client.Id.Value}", Guid.NewGuid().ToString(), true, false);
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var binding = TelegramIdentityBinding.CreatePending(Tenant, telegramUserId: 111, telegramChatId: 999, displayName: null, languageCode: "uk");
        binding.Activate(client.LinkedActorId!.Value);
        var sender = new FakeSender(new TelegramSendResult(true, "ok"));

        await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification, new FakeBindingRepository(binding), new FakeClientRepository(client), sender,
            new MarkNotificationSentHandler(notifications), new MarkNotificationFailedHandler(notifications), new MarkNotificationUndeliverableHandler(notifications),
            NullLogger.Instance, CancellationToken.None, personalLink: (_, _) => Task.FromResult<string?>("https://flowos.test/b/tok"));

        Assert.Equal(carries, sender.LastButtons?.Any(b => b.Url == "https://flowos.test/b/tok") ?? false);
        Assert.DoesNotContain(notification.Parameters.Values, v => v.Contains("/b/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ThePlatformBotsText_EndsWithTheLink_AndALinkThatFailsStillSendsTheMessage()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        foreach (var fails in new[] { false, true })
        {
            var notification = NotificationRequest.Create(Tenant, NotificationChannel.Telegram, "booking.confirmed", $"actor:{actor.Value}", Guid.NewGuid().ToString(), true, false);
            var notifications = new FakeNotificationRepository();
            await notifications.TryAddAsync(notification, CancellationToken.None);
            var bot = new FakeBot(configured: true);

            await TelegramNotificationDispatchWorker.ProcessOneAsync(
                notification, new FakeBindingRepository(), new FakeClientRepository(), new FakeSender(new TelegramSendResult(true, "studio")),
                new MarkNotificationSentHandler(notifications), new MarkNotificationFailedHandler(notifications), new MarkNotificationUndeliverableHandler(notifications),
                NullLogger.Instance, CancellationToken.None, platform: Platform(bot, APlatformBinding(actor)),
                personalLink: (_, _) => fails ? throw new InvalidOperationException("booking.not_found") : Task.FromResult<string?>("https://flowos.test/b/tok"));

            var text = Assert.Single(bot.Sent).Text;
            Assert.Equal(!fails, text.EndsWith("\nhttps://flowos.test/b/tok", StringComparison.Ordinal));
        }
    }

    private sealed class FakeSender(TelegramSendResult result) : INotificationSender
    {
        public IReadOnlyDictionary<string, string>? LastParameters { get; private set; }

        public bool Called { get; private set; }

        public IReadOnlyList<TelegramButton>? LastButtons { get; private set; }

        public Task<TelegramSendResult> SendAsync(
            TenantId tenantId, long chatId, string templateKey, string? userLocale, CancellationToken ct,
            IReadOnlyDictionary<string, string>? parameters = null, IReadOnlyList<TelegramButton>? buttons = null)
        {
            LastParameters = parameters;
            LastButtons = buttons;
            Called = true;
            return Task.FromResult(result);
        }
    }
}
