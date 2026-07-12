using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Notifications;
using Xunit;

namespace FlowOS.Tests.Component;

// #1892: TelegramNotificationDispatchWorker.ProcessOneAsync per-item branching
// (recipient resolution, send outcome -> MarkSent/MarkFailed).
public sealed class TelegramNotificationDispatchWorkerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static NotificationRequest MakeRequest(string recipientRef) =>
        NotificationRequest.Create(Tenant, NotificationChannel.Telegram, "attendance.present", recipientRef, "corr-1", true, false);

    [Fact]
    public async Task ProcessOneAsync_UnparseableRecipientRef_MarksFailedNotResolved_NoRetryConsumed()
    {
        var notification = MakeRequest("not-a-typed-ref");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(),
            new FakeSender(new TelegramSendResult(true, "ignored")),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientNotResolved, notification.FailureCode);
    }

    [Fact]
    public async Task ProcessOneAsync_NoActiveBinding_MarksFailedNotResolved()
    {
        var clientId = Guid.NewGuid();
        var notification = MakeRequest($"client:{clientId}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(), // empty — no binding for this client
            new FakeSender(new TelegramSendResult(true, "ignored")),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientNotResolved, notification.FailureCode);
    }

    [Fact]
    public async Task ProcessOneAsync_ResolvedRecipient_SendSucceeds_MarksSent()
    {
        var clientId = Guid.NewGuid();
        var notification = MakeRequest($"client:{clientId}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);

        var binding = TelegramIdentityBinding.CreatePending(Tenant, telegramUserId: 111, telegramChatId: 999, displayName: null, languageCode: "uk");
        binding.Activate(clientId);

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(binding),
            new FakeSender(new TelegramSendResult(true, "provider-msg-1")),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            CancellationToken.None);

        Assert.True(result);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal("provider-msg-1", notification.ProviderMessageId);
    }

    [Fact]
    public async Task ProcessOneAsync_ResolvedRecipient_SendFails_MarksFailedDeliveryFailed()
    {
        var clientId = Guid.NewGuid();
        var notification = MakeRequest($"client:{clientId}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);

        var binding = TelegramIdentityBinding.CreatePending(Tenant, telegramUserId: 111, telegramChatId: 999, displayName: null, languageCode: "uk");
        binding.Activate(clientId);

        var result = await TelegramNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(binding),
            new FakeSender(new TelegramSendResult(false, null)),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, notification.FailureCode);
    }

    private sealed class FakeNotificationRepository : INotificationRepository
    {
        private readonly List<NotificationRequest> _store = [];

        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken ct) =>
            Task.FromResult(_store.FirstOrDefault(n => n.Id == id && n.TenantId == tenantId));
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);

        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => n.TenantId == tenantId)]);
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => n.Channel == channel)]);
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(0);
        public Task<bool> ExistsForCorrelationAsync(TenantId tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) =>
            Task.FromResult(false);
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => n.TenantId == tenantId && recipientRefs.Contains(n.RecipientRef))]);
        public Task<int> GetUnreadCountByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => Task.FromResult(0);
        public Task MarkReadByRecipientRefsAsync(TenantId tenantId, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct) { _store.Add(notification); return Task.FromResult(true); }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeBindingRepository(TelegramIdentityBinding? binding = null) : ITelegramIdentityBindingRepository
    {
        public Task<TelegramIdentityBinding?> FindAsync(TenantId tenantId, long telegramUserId, CancellationToken ct) =>
            Task.FromResult(binding is not null && binding.TenantId == tenantId && binding.TelegramUserId == telegramUserId ? binding : null);
        public Task<TelegramIdentityBinding?> FindActiveByClientIdAsync(TenantId tenantId, Guid clientId, CancellationToken ct) =>
            Task.FromResult(binding is not null && binding.TenantId == tenantId && binding.ClientId == clientId
                && binding.Status == TelegramBindingStatus.Active ? binding : null);
        public Task AddAsync(TelegramIdentityBinding b, CancellationToken ct) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeSender(TelegramSendResult result) : INotificationSender
    {
        public Task<TelegramSendResult> SendAsync(TenantId tenantId, long chatId, string templateKey, string? userLocale, CancellationToken ct) =>
            Task.FromResult(result);
    }
}
