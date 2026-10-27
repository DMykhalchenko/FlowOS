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
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Notifications;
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
            IReadOnlyDictionary<string, string>? parameters = null) => throw exception;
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

    private sealed class FakeSender(TelegramSendResult result) : INotificationSender
    {
        public IReadOnlyDictionary<string, string>? LastParameters { get; private set; }

        public Task<TelegramSendResult> SendAsync(
            TenantId tenantId, long chatId, string templateKey, string? userLocale, CancellationToken ct,
            IReadOnlyDictionary<string, string>? parameters = null)
        {
            LastParameters = parameters;
            return Task.FromResult(result);
        }
    }
}
