using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

file sealed class FakeNotificationRepository : INotificationRepository
{
    private readonly List<NotificationRequest> _store = [];
    public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(n => n.Id == id && n.TenantId == tenantId));
    public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationRequest>>(
            _store.Where(n => n.TenantId == tenantId && n.Status == NotificationDeliveryStatus.Requested).ToList());
    public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(
        NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationRequest>>(_store
            .Where(n => n.Channel == channel
                && (n.Status == NotificationDeliveryStatus.Requested
                    || (n.Status == NotificationDeliveryStatus.Failed && n.RetryCount < maxRetryCount)))
            .OrderBy(n => n.RequestedAtUtc)
            .Take(batchSize)
            .ToList());
    public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.Count(n => n.TenantId == tenantId && !n.IsRead));
    public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct)
    {
        foreach (var n in _store.Where(n => n.TenantId == tenantId && !n.IsRead))
            n.MarkRead(readAtUtc);
        return Task.CompletedTask;
    }
    public Task AddAsync(NotificationRequest n, CancellationToken ct) { _store.Add(n); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class NotificationsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static RequestNotificationCommand Cmd(bool channelConfigured = true, bool duplicate = false) =>
        new(Tenant, NotificationChannel.Telegram, "attendance.present", $"client:{Guid.NewGuid()}", "booking:abc", channelConfigured, duplicate);

    [Fact]
    public async Task RequestNotification_ValidInput_ReturnsRequestedDto()
    {
        var repo = new FakeNotificationRepository();
        var dto = await new RequestNotificationHandler(repo).HandleAsync(Cmd(), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
        Assert.Equal("Telegram", dto.Channel);
    }

    [Fact]
    public async Task RequestNotification_ChannelNotConfigured_Throws()
    {
        var repo = new FakeNotificationRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RequestNotificationHandler(repo).HandleAsync(Cmd(channelConfigured: false), CancellationToken.None));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("client:1")]
    [InlineData("actor:3fa85f64-5717-4562-b3fc-2c963f66afa6")]
    public async Task RequestNotification_TelegramWithUnroutableRecipientRef_Throws(string recipientRef)
    {
        var repo = new FakeNotificationRepository();
        var command = new RequestNotificationCommand(
            Tenant, NotificationChannel.Telegram, "attendance.present", recipientRef, "booking:abc", true, false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RequestNotificationHandler(repo).HandleAsync(command, CancellationToken.None));
        Assert.Equal("notification.invalid_recipient_ref", ex.Message);
    }

    [Fact]
    public async Task RequestNotification_Duplicate_Throws()
    {
        var repo = new FakeNotificationRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RequestNotificationHandler(repo).HandleAsync(Cmd(duplicate: true), CancellationToken.None));
    }

    [Fact]
    public async Task GetPendingNotifications_ReturnsTenantScoped()
    {
        var otherTenant = TenantId.New();
        var repo = new FakeNotificationRepository();
        var handler = new RequestNotificationHandler(repo);

        await handler.HandleAsync(Cmd(), CancellationToken.None);
        await handler.HandleAsync(Cmd(), CancellationToken.None);
        await handler.HandleAsync(
            new RequestNotificationCommand(otherTenant, NotificationChannel.Email, "x", "r", "c", true, false),
            CancellationToken.None);

        var result = await new GetPendingNotificationsQueryHandler(repo).HandleAsync(
            new GetPendingNotificationsQuery(Tenant), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, n => Assert.Equal("Requested", n.Status));
    }

    [Fact]
    public async Task MarkNotificationSent_TransitionsToSent()
    {
        var repo = new FakeNotificationRepository();
        var dto = await new RequestNotificationHandler(repo).HandleAsync(Cmd(), CancellationToken.None);

        var changed = await new MarkNotificationSentHandler(repo).HandleAsync(
            new MarkNotificationSentCommand(new NotificationId(dto.Id), Tenant, "attempt-1", "msg-123", DateTimeOffset.UtcNow),
            CancellationToken.None);

        Assert.True(changed);
        var found = await repo.FindAsync(new NotificationId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(NotificationDeliveryStatus.Sent, found!.Status);
    }

    [Fact]
    public async Task MarkNotificationSent_AlreadySent_IsIdempotent()
    {
        var repo = new FakeNotificationRepository();
        var dto = await new RequestNotificationHandler(repo).HandleAsync(Cmd(), CancellationToken.None);
        var handler = new MarkNotificationSentHandler(repo);
        var id = new NotificationId(dto.Id);

        var first = await handler.HandleAsync(
            new MarkNotificationSentCommand(id, Tenant, "attempt-1", "msg-123", DateTimeOffset.UtcNow), CancellationToken.None);
        var second = await handler.HandleAsync(
            new MarkNotificationSentCommand(id, Tenant, "attempt-2", "msg-456", DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.True(first);
        Assert.False(second);
    }

    [Fact]
    public async Task MarkNotificationFailed_TransitionsToFailed_AndIncrementsRetryCount()
    {
        var repo = new FakeNotificationRepository();
        var dto = await new RequestNotificationHandler(repo).HandleAsync(Cmd(), CancellationToken.None);

        var changed = await new MarkNotificationFailedHandler(repo).HandleAsync(
            new MarkNotificationFailedCommand(new NotificationId(dto.Id), Tenant, "attempt-1", "notification.delivery_failed", DateTimeOffset.UtcNow, true),
            CancellationToken.None);

        Assert.True(changed);
        var found = await repo.FindAsync(new NotificationId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(NotificationDeliveryStatus.Failed, found!.Status);
        Assert.Equal(1, found.RetryCount);
    }

    [Fact]
    public async Task MarkNotificationFailed_NotFound_Throws()
    {
        var repo = new FakeNotificationRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MarkNotificationFailedHandler(repo).HandleAsync(
                new MarkNotificationFailedCommand(NotificationId.New(), Tenant, "attempt-1", "notification.delivery_failed", DateTimeOffset.UtcNow, false),
                CancellationToken.None));
    }

    [Fact]
    public async Task GetDueForDelivery_ReturnsRequestedAndUnderRetryCeilingFailed_ExcludesOverCeiling()
    {
        var repo = new FakeNotificationRepository();
        var requested = await new RequestNotificationHandler(repo).HandleAsync(Cmd(), CancellationToken.None);
        var toFail = await new RequestNotificationHandler(repo).HandleAsync(Cmd(), CancellationToken.None);

        var failHandler = new MarkNotificationFailedHandler(repo);
        var failId = new NotificationId(toFail.Id);
        // Fail it twice (RetryCount -> 2), still under a ceiling of 3.
        await failHandler.HandleAsync(new MarkNotificationFailedCommand(failId, Tenant, "a1", "x", DateTimeOffset.UtcNow, true), CancellationToken.None);
        await failHandler.HandleAsync(new MarkNotificationFailedCommand(failId, Tenant, "a2", "x", DateTimeOffset.UtcNow, true), CancellationToken.None);

        var due = await repo.GetDueForDeliveryAsync(NotificationChannel.Telegram, maxRetryCount: 3, batchSize: 25, CancellationToken.None);

        Assert.Equal(2, due.Count);
        Assert.Contains(due, n => n.Id.Value == requested.Id);
        Assert.Contains(due, n => n.Id.Value == toFail.Id);

        // Fail a third time -> RetryCount reaches the ceiling, excluded from the next sweep.
        await failHandler.HandleAsync(new MarkNotificationFailedCommand(failId, Tenant, "a3", "x", DateTimeOffset.UtcNow, false), CancellationToken.None);
        var dueAfterCeiling = await repo.GetDueForDeliveryAsync(NotificationChannel.Telegram, maxRetryCount: 3, batchSize: 25, CancellationToken.None);

        Assert.Single(dueAfterCeiling);
        Assert.DoesNotContain(dueAfterCeiling, n => n.Id.Value == toFail.Id);
    }
}
