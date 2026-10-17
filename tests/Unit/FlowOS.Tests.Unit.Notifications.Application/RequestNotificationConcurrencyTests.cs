using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #2953 — RequestNotificationHandler's lookups all run on the ONE scoped NotificationsDbContext (via the
// injected repositories). EF Core forbids two operations on a single context at once. This gate mimics
// that rule: a second Guard while one is open throws the very «A second operation was started on this
// context instance» error EF does. Wired into the two repositories hit by two DIFFERENT lookup tasks
// (duplicate-check via INotificationRepository; deferral via IQuietHoursRepository), it deterministically
// catches a regression to the old Task.WhenAll — which raced, threw, was swallowed, and killed the
// first-run nudge silently. The sequential fix keeps max concurrency at 1.
file sealed class ContextGate
{
    private int _inFlight;
    public int MaxConcurrency { get; private set; }

    public async Task GuardAsync()
    {
        var n = Interlocked.Increment(ref _inFlight);
        MaxConcurrency = Math.Max(MaxConcurrency, n);
        if (n > 1)
        {
            Interlocked.Decrement(ref _inFlight);
            throw new InvalidOperationException(
                "A second operation was started on this context instance before a previous operation completed.");
        }
        // Stay «in flight» long enough that any genuinely-concurrent second operation starts (and trips the
        // guard) before this one releases — Task.Yield released so fast the decrement raced the next start
        // and the overlap went unseen. Sequential callers wait this out one at a time, so it never trips.
        await Task.Delay(50);
        Interlocked.Decrement(ref _inFlight);
    }
}

file sealed class GatedNotificationRepository(ContextGate gate) : INotificationRepository
{
    public async Task<bool> ExistsForCorrelationAsync(TenantId? t, string r, string c, NotificationChannel ch, string tk, CancellationToken ct)
    { await gate.GuardAsync(); return false; }
    public Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? t, string r, string c, NotificationChannel ch, string tk, CancellationToken ct) => Task.FromResult(false);
    public async Task<bool> TryAddAsync(NotificationRequest n, CancellationToken ct)
    { await gate.GuardAsync(); return true; }

    // Not exercised by RequestNotificationHandler.
    public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? t, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId t, DateTimeOffset f, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId t, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel c, int m, int b, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<int> GetUnreadCountAsync(TenantId t, CancellationToken ct) => throw new NotSupportedException();
    public Task MarkAllReadAsync(TenantId t, DateTimeOffset r, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> r, CancellationToken ct) => throw new NotSupportedException();
    public Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> r, CancellationToken ct) => throw new NotSupportedException();
    public Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> r, DateTimeOffset a, CancellationToken ct) => throw new NotSupportedException();
    public Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> r, DateTimeOffset a, CancellationToken ct) => throw new NotSupportedException();
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class GatedQuietHoursRepository(ContextGate gate) : IQuietHoursRepository
{
    public async Task<PlatformQuietHours?> FindAsync(PlatformActorId actorId, CancellationToken ct)
    { await gate.GuardAsync(); return null; }
    public Task AddAsync(PlatformQuietHours q, CancellationToken ct) => throw new NotSupportedException();
    public Task RemoveAsync(PlatformQuietHours q, CancellationToken ct) => throw new NotSupportedException();
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class RequestNotificationConcurrencyTests
{
    [Fact]
    public async Task Request_SerialisesItsLookups_OnTheSharedContext()
    {
        var gate = new ContextGate();
        var handler = new RequestNotificationHandler(
            new GatedNotificationRepository(gate),
            new FakeNotificationPreferenceRepository(),
            new FakePlatformNotificationPreferenceRepository(),
            new GatedQuietHoursRepository(gate),
            new FakeDigestPreferenceRepository(),
            new FakeTenantNotificationDefaultsRepository(),
            TimeProvider.System);

        // Actor recipient + an Operational/Normal template (the unknown-key default): channel-config,
        // duplicate-check and deferral all run — and the duplicate-check and deferral tasks each touch a
        // gated repository, so the buggy concurrent version overlaps them and the gate throws.
        var recipient = RecipientRef.ForActor(Guid.NewGuid()).ToString();
        var dto = await handler.HandleAsync(
            new RequestNotificationCommand(TenantId.Platform, NotificationChannel.Messenger, "test.request", recipient, "corr"),
            CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(1, gate.MaxConcurrency);
    }
}
