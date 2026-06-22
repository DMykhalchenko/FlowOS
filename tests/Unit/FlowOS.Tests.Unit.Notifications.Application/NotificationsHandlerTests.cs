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
        new(Tenant, NotificationChannel.Telegram, "attendance.present", "client:1", "booking:abc", channelConfigured, duplicate);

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
}
