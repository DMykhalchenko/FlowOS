using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

internal sealed class FakeNotificationRepository : INotificationRepository
{
    private readonly List<NotificationRequest> _store = [];
    public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(n => n.Id == id && n.TenantId == tenantId));
    public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationRequest>>(_store.Where(n => n.TenantId == tenantId && n.RequestedAtUtc >= from && n.RequestedAtUtc <= to).OrderByDescending(n => n.RequestedAtUtc).ToList());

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
    public Task<bool> ExistsForCorrelationAsync(
        TenantId tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct)
        => Task.FromResult(_store.Any(n =>
            n.TenantId == tenantId && n.RecipientRef == recipientRef && n.CorrelationKey == correlationKey
            && n.Channel == channel && n.TemplateKey == templateKey));
    public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct)
    {
        foreach (var n in _store.Where(n => n.TenantId == tenantId && !n.IsRead))
            n.MarkRead(readAtUtc);
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(
        TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationRequest>>(_store
            .Where(n => n.TenantId == tenantId && recipientRefs.Contains(n.RecipientRef))
            .OrderByDescending(n => n.RequestedAtUtc)
            .ToList());
    public Task<int> GetUnreadCountByRecipientRefsAsync(
        TenantId tenantId, IReadOnlyCollection<string> recipientRefs, CancellationToken ct)
        => Task.FromResult(_store.Count(n =>
            n.TenantId == tenantId && !n.IsRead && recipientRefs.Contains(n.RecipientRef)));
    public Task MarkReadByRecipientRefsAsync(
        TenantId tenantId, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct)
    {
        foreach (var n in _store.Where(n =>
            n.TenantId == tenantId && !n.IsRead && recipientRefs.Contains(n.RecipientRef)))
            n.MarkRead(readAtUtc);
        return Task.CompletedTask;
    }
    public Task<bool> TryAddAsync(NotificationRequest n, CancellationToken ct)
    {
        // Mirrors the DB's filtered unique index (pending correlation) in-memory, for the race test.
        var isDuplicate = _store.Any(existing =>
            existing.TenantId == n.TenantId && existing.RecipientRef == n.RecipientRef
            && existing.CorrelationKey == n.CorrelationKey && existing.Channel == n.Channel
            && existing.TemplateKey == n.TemplateKey && existing.Status == NotificationDeliveryStatus.Requested
            && existing.Id != n.Id);
        if (isDuplicate) return Task.FromResult(false);
        _store.Add(n);
        return Task.FromResult(true);
    }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class FakeNotificationPreferenceRepository : INotificationPreferenceRepository
{
    private readonly List<NotificationPreference> _store = [];
    public Task<NotificationPreference?> FindAsync(
        TenantId tenantId, string recipientId, string notificationType, NotificationChannel channel, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p =>
            p.TenantId == tenantId && p.RecipientId == recipientId && p.NotificationType == notificationType && p.Channel == channel));
    public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAsync(TenantId tenantId, string recipientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<NotificationPreference>>(
            _store.Where(p => p.TenantId == tenantId && p.RecipientId == recipientId).ToList());
    public Task AddAsync(NotificationPreference preference, CancellationToken ct) { _store.Add(preference); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class NotificationsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static RequestNotificationCommand Cmd(string? recipientRef = null) =>
        new(Tenant, NotificationChannel.Telegram, "attendance.present", recipientRef ?? $"client:{Guid.NewGuid()}", "booking:abc");

    private static RequestNotificationHandler Handler(FakeNotificationRepository repo, FakeNotificationPreferenceRepository? preferences = null)
        => new(repo, preferences ?? new FakeNotificationPreferenceRepository());

    [Fact]
    public async Task RequestNotification_ValidInput_ReturnsRequestedDto()
    {
        var repo = new FakeNotificationRepository();
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
        Assert.Equal("Telegram", dto.Channel);
    }

    [Fact]
    public async Task RequestNotification_NoPreferenceRow_DefaultsToEnabled()
    {
        // No NotificationPreference row exists for this (recipient, type, channel) — opt-out model:
        // absence of an explicit preference must not silently block delivery.
        var repo = new FakeNotificationRepository();
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task RequestNotification_PreferenceDisabled_Throws()
    {
        var repo = new FakeNotificationRepository();
        var preferences = new FakeNotificationPreferenceRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";
        var preference = NotificationPreference.Create(
            Tenant, recipientRef, "attendance.present", NotificationChannel.Telegram, isEnabled: false, isMandatory: false);
        await preferences.AddAsync(preference, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, preferences).HandleAsync(Cmd(recipientRef), CancellationToken.None));
        Assert.Equal("notification.channel_not_configured", ex.Message);
    }

    [Fact]
    public async Task RequestNotification_PreferenceEnabled_Succeeds()
    {
        var repo = new FakeNotificationRepository();
        var preferences = new FakeNotificationPreferenceRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";
        var preference = NotificationPreference.Create(
            Tenant, recipientRef, "attendance.present", NotificationChannel.Telegram, isEnabled: true, isMandatory: false);
        await preferences.AddAsync(preference, CancellationToken.None);

        var dto = await Handler(repo, preferences).HandleAsync(Cmd(recipientRef), CancellationToken.None);
        Assert.Equal("Requested", dto.Status);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("client:1")]
    [InlineData("actor:3fa85f64-5717-4562-b3fc-2c963f66afa6")]
    public async Task RequestNotification_TelegramWithUnroutableRecipientRef_Throws(string recipientRef)
    {
        var repo = new FakeNotificationRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None));
        Assert.Equal("notification.invalid_recipient_ref", ex.Message);
    }

    [Fact]
    public async Task RequestNotification_SameCorrelationChannelTemplateRecipient_Throws()
    {
        var repo = new FakeNotificationRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";

        await Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None));
        Assert.Equal("notification.duplicate_request", ex.Message);
    }

    [Fact]
    public async Task RequestNotification_SameCorrelationDifferentTemplate_IsNotADuplicate()
    {
        var repo = new FakeNotificationRepository();
        var recipientRef = $"client:{Guid.NewGuid()}";

        await Handler(repo).HandleAsync(Cmd(recipientRef), CancellationToken.None);

        var dto = await Handler(repo).HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Telegram, "booking.confirmed", recipientRef, "booking:abc"),
            CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task GetPendingNotifications_ReturnsTenantScoped()
    {
        var otherTenant = TenantId.New();
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);

        await handler.HandleAsync(Cmd(), CancellationToken.None);
        await handler.HandleAsync(Cmd(), CancellationToken.None);
        await handler.HandleAsync(
            new RequestNotificationCommand(otherTenant, NotificationChannel.Email, "x", "r", "c"),
            CancellationToken.None);

        var result = await new GetPendingNotificationsQueryHandler(repo).HandleAsync(
            new GetPendingNotificationsQuery(Tenant), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, n => Assert.Equal("Requested", n.Status));
    }

    [Fact]
    public async Task GetNotificationsByRecipient_ReturnsOnlyMatchingRecipientRefsInTenant_NewestFirst()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var myRef = $"client:{Guid.NewGuid()}";
        var otherRef = $"client:{Guid.NewGuid()}";

        var first = await handler.HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Telegram, "attendance.present", myRef, "booking:1"),
            CancellationToken.None);
        await Task.Delay(5);
        var second = await handler.HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.Telegram, "attendance.present", myRef, "booking:2"),
            CancellationToken.None);
        await handler.HandleAsync(Cmd(otherRef), CancellationToken.None);
        await handler.HandleAsync(
            new RequestNotificationCommand(TenantId.New(), NotificationChannel.Email, "x", myRef, "c"),
            CancellationToken.None);

        var result = await new GetNotificationsByRecipientQueryHandler(repo).HandleAsync(
            new GetNotificationsByRecipientQuery(Tenant, [myRef]), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, n => Assert.Equal(myRef, n.RecipientRef));
        Assert.Equal(second.Id, result[0].Id);
        Assert.Equal(first.Id, result[1].Id);
    }

    [Fact]
    public async Task GetUnreadNotificationCountByRecipient_CountsOnlyUnreadForThoseRefs()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var actorRef = $"client:{Guid.NewGuid()}";
        var clientRef = $"client:{Guid.NewGuid()}";
        var otherRef = $"client:{Guid.NewGuid()}";

        await handler.HandleAsync(Cmd(actorRef), CancellationToken.None);
        await handler.HandleAsync(Cmd(clientRef), CancellationToken.None);
        await handler.HandleAsync(Cmd(otherRef), CancellationToken.None);

        var count = await new GetUnreadNotificationCountByRecipientQueryHandler(repo).HandleAsync(
            new GetUnreadNotificationCountByRecipientQuery(Tenant, [actorRef, clientRef]), CancellationToken.None);

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task MarkNotificationsReadByRecipient_MarksOnlyMatchingRefs_LeavesOthersUnread()
    {
        var repo = new FakeNotificationRepository();
        var handler = Handler(repo);
        var myRef = $"client:{Guid.NewGuid()}";
        var otherRef = $"client:{Guid.NewGuid()}";

        var mine = await handler.HandleAsync(Cmd(myRef), CancellationToken.None);
        var theirs = await handler.HandleAsync(Cmd(otherRef), CancellationToken.None);

        await new MarkNotificationsReadByRecipientHandler(repo).HandleAsync(
            new MarkNotificationsReadByRecipientCommand(Tenant, [myRef], DateTimeOffset.UtcNow), CancellationToken.None);

        var mineFound = await repo.FindAsync(new NotificationId(mine.Id), Tenant, CancellationToken.None);
        var theirsFound = await repo.FindAsync(new NotificationId(theirs.Id), Tenant, CancellationToken.None);
        Assert.True(mineFound!.IsRead);
        Assert.False(theirsFound!.IsRead);
    }

    [Fact]
    public async Task MarkNotificationSent_TransitionsToSent()
    {
        var repo = new FakeNotificationRepository();
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);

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
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);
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
        var dto = await Handler(repo).HandleAsync(Cmd(), CancellationToken.None);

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
        var handler = Handler(repo);
        var requested = await handler.HandleAsync(Cmd(), CancellationToken.None);
        var toFail = await handler.HandleAsync(Cmd(), CancellationToken.None);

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
