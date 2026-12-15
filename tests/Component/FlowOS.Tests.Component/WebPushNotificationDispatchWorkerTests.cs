// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7454 — the Web-Push dispatcher: a push goes to each of the person's devices, a 404/410 removes that device (DoD), and the notification is
// marked by the overall outcome.
public sealed class WebPushNotificationDispatchWorkerTests
{
    private sealed class FakePushRepo : IPushSubscriptionRepository
    {
        public readonly List<PushSubscription> Store = [];
        public readonly List<PushSubscription> Removed = [];

        public Task<PushSubscription?> FindByEndpointAsync(string endpoint, CancellationToken ct)
            => Task.FromResult(Store.FirstOrDefault(s => s.Endpoint == endpoint));
        public Task<IReadOnlyList<PushSubscription>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PushSubscription>>([.. Store.Where(s => s.ActorId == actorId)]);
        public Task AddAsync(PushSubscription s, CancellationToken ct) { Store.Add(s); return Task.CompletedTask; }
        public Task RemoveAsync(PushSubscription s, CancellationToken ct) { Store.Remove(s); Removed.Add(s); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<bool> TrySaveRegistrationAsync(CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class ScriptedSender(params WebPushOutcome[] outcomes) : IWebPushSender
    {
        private int _i;
        public int Calls { get; private set; }
        public bool IsConfigured => true;
        public Task<WebPushOutcome> SendAsync(WebPushTarget target, WebPushPayload payload, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(outcomes[System.Math.Min(_i++, outcomes.Length - 1)]);
        }
    }

    private static readonly PlatformActorId Actor = PlatformActorId.New();

    private static NotificationRequest ARequest() =>
        NotificationRequest.Create(
            null, NotificationChannel.WebPush, "attendance.class.closed", $"actor:{Actor.Value}", $"corr-{Guid.NewGuid():N}",
            channelConfigured: true, duplicateRequest: false, parameters: new Dictionary<string, string>());

    private static PushSubscription Device(string endpoint) => PushSubscription.Register(Actor, endpoint, "p", "a", null, DateTimeOffset.UtcNow);

    private static (IServiceProvider Services, FakePushRepo Push, NotificationRequest Request) Harness(FakePushRepo push)
    {
        var notification = ARequest();
        var repo = Substitute.For<INotificationRepository>();
        repo.FindAsync(notification.Id, Arg.Any<TenantId?>(), Arg.Any<CancellationToken>()).Returns(notification);
        repo.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var payload = Substitute.For<IWebPushPayloadResolver>();
        payload.Resolve(Arg.Any<NotificationRequest>()).Returns(new WebPushPayload("T", "B", "/me/feed", "tag"));

        var services = new ServiceCollection()
            .AddSingleton(new MarkNotificationSentHandler(repo))
            .AddSingleton(new MarkNotificationFailedHandler(repo))
            .AddSingleton(new MarkNotificationUndeliverableHandler(repo))
            .AddSingleton<IPushSubscriptionRepository>(push)
            .AddSingleton(payload)
            .BuildServiceProvider();
        return (services, push, notification);
    }

    private static Task<bool> Run(IServiceProvider services, NotificationRequest n, IWebPushSender sender)
        => WebPushNotificationDispatchWorker.ProcessOneAsync(n, services, sender, NullLogger.Instance, CancellationToken.None);

    // flowos-ops#3376 — a row that cannot be worded spends an attempt; thrown past the worker it stayed due and logged the same error on every tick.
    [Fact]
    public async Task ANotificationWithoutText_IsMarkedFailed_AndSentNowhere()
    {
        var push = new FakePushRepo();
        push.Store.Add(Device("https://push.example/ep-live"));
        var (services, _, n) = Harness(push);
        services.GetRequiredService<IWebPushPayloadResolver>().Resolve(n).Returns(_ => throw new InvalidOperationException("notification.email_template_missing"));
        var sender = new ScriptedSender(WebPushOutcome.Sent);

        var delivered = await Run(services, n, sender);

        Assert.False(delivered);
        Assert.Equal(0, sender.Calls);
        Assert.Equal(1, n.RetryCount);
    }

    [Fact]
    public async Task AGoneDevice_IsRemoved()
    {
        var push = new FakePushRepo();
        var device = Device("https://push.example/ep-gone");
        push.Store.Add(device);
        var (services, _, n) = Harness(push);

        var delivered = await Run(services, n, new ScriptedSender(WebPushOutcome.Gone));

        Assert.False(delivered);
        Assert.Empty(push.Store);
        Assert.Contains(device, push.Removed);
    }

    [Fact]
    public async Task ASentDevice_IsKept_AndTheNotificationIsDelivered()
    {
        var push = new FakePushRepo();
        push.Store.Add(Device("https://push.example/ep-live"));
        var (services, _, n) = Harness(push);

        var delivered = await Run(services, n, new ScriptedSender(WebPushOutcome.Sent));

        Assert.True(delivered);
        Assert.Single(push.Store);
        Assert.Empty(push.Removed);
    }

    [Fact]
    public async Task TwoDevices_OneLiveOneGone_SendsAndRemovesOnlyTheGone()
    {
        var push = new FakePushRepo();
        push.Store.Add(Device("https://push.example/ep-live"));
        var gone = Device("https://push.example/ep-gone");
        push.Store.Add(gone);
        var (services, _, n) = Harness(push);

        var delivered = await Run(services, n, new ScriptedSender(WebPushOutcome.Sent, WebPushOutcome.Gone));

        Assert.True(delivered);
        Assert.Single(push.Store);
        Assert.Equal([gone], push.Removed);
    }

    [Fact]
    public async Task NoDevice_IsUndeliverable_AndTheSenderIsNeverCalled()
    {
        var push = new FakePushRepo();
        var (services, _, n) = Harness(push);
        var sender = new ScriptedSender(WebPushOutcome.Sent);

        var delivered = await Run(services, n, sender);

        Assert.False(delivered);
        Assert.Equal(0, sender.Calls);
    }

    // AUD-NOTI-019 (#8691) — a sender that throws (an unreachable endpoint surfacing as HttpRequestException) used to escape to the tick-level catch:
    // the row stayed Requested and RetryCount never moved. Control: ASentDevice_IsKept_AndTheNotificationIsDelivered shows the same harness delivers.
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ThrowingSender(Exception exception) : IWebPushSender
    {
        public bool IsConfigured => true;
        public Task<WebPushOutcome> SendAsync(WebPushTarget target, WebPushPayload payload, CancellationToken ct) => throw exception;
    }

    [Fact]
    public async Task AnUnmappedSenderException_IsMarkedFailed_AndRetryCountReachesTheCeiling()
    {
        var push = new FakePushRepo();
        push.Store.Add(Device("https://push.example/ep-unreachable"));
        var (services, _, n) = Harness(push);
        var instant = new DateTimeOffset(2026, 10, 27, 9, 30, 0, TimeSpan.Zero);

        for (var attempt = 1; attempt <= WebPushDeliveryRetry.MaxAttempts; attempt++)
        {
            var delivered = await WebPushNotificationDispatchWorker.ProcessOneAsync(
                n, services, new ThrowingSender(new HttpRequestException("connection refused")), NullLogger.Instance,
                CancellationToken.None, new FixedClock(instant));

            Assert.False(delivered);
            Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
            Assert.Equal(attempt, n.RetryCount);
            Assert.Equal("push_transient", n.FailureCode);
            Assert.Equal(attempt < WebPushDeliveryRetry.MaxAttempts, n.WillRetry);
            Assert.Equal(instant, n.FailedAtUtc);
        }

        Assert.Single(push.Store);
    }

    [Fact]
    public async Task OneDeviceThrowing_DoesNotStopTheNextDeviceFromBeingTried()
    {
        var push = new FakePushRepo();
        push.Store.Add(Device("https://push.example/ep-throws"));
        push.Store.Add(Device("https://push.example/ep-live"));
        var (services, _, n) = Harness(push);

        var delivered = await WebPushNotificationDispatchWorker.ProcessOneAsync(
            n, services, new ThrowThenSend(), NullLogger.Instance, CancellationToken.None);

        Assert.True(delivered);
        Assert.Equal(NotificationDeliveryStatus.Sent, n.Status);
    }

    private sealed class ThrowThenSend : IWebPushSender
    {
        private int _calls;
        public bool IsConfigured => true;
        public Task<WebPushOutcome> SendAsync(WebPushTarget target, WebPushPayload payload, CancellationToken ct) =>
            _calls++ == 0 ? throw new HttpRequestException("connection refused") : Task.FromResult(WebPushOutcome.Sent);
    }
}
