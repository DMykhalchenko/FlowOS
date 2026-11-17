using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// DEC-265 (D22-R1…R5) — the dispatcher requests the channels of a class, the push guard holds at the one entry, and a delivered push suppresses its fallback.
public sealed class DispatchByUrgencyTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly string Recipient = RecipientRef.ForActor(Actor.Value).ToString();
    private static readonly NotificationChannel[] External = [NotificationChannel.Telegram, NotificationChannel.Email];

    private sealed class Rig
    {
        public List<NotificationRequest> Added { get; } = [];
        public HashSet<NotificationChannel> Muted { get; } = [];
        public DispatchByUrgencyHandler Dispatcher { get; }
        public RequestNotificationHandler Request { get; }

        public Rig(bool hasPush)
        {
            var notifications = Substitute.For<INotificationRepository>();
            notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
                .Returns(ci => { Added.Add(ci.Arg<NotificationRequest>()); return true; });

            var platformPreferences = Substitute.For<IPlatformNotificationPreferenceRepository>();
            platformPreferences.FindAsync(Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<CancellationToken>())
                .Returns(ci => Muted.Contains(ci.ArgAt<NotificationChannel>(2))
                    ? PlatformNotificationPreference.Create(ci.ArgAt<PlatformActorId>(0), ci.ArgAt<string>(1), ci.ArgAt<NotificationChannel>(2), false, isMandatory: false)
                    : null);

            Request = new RequestNotificationHandler(
                notifications, Substitute.For<INotificationPreferenceRepository>(), platformPreferences, Substitute.For<IQuietHoursRepository>(),
                Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);

            var push = Substitute.For<IPushSubscriptionRepository>();
            push.GetByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(hasPush
                    ? Task.FromResult<IReadOnlyList<PushSubscription>>([PushSubscription.Register(Actor, "https://push.example.com/1", "p256dh", "auth", null, new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.Zero))])
                    : Task.FromResult<IReadOnlyList<PushSubscription>>([]));
            Dispatcher = new DispatchByUrgencyHandler(Request, push);
        }

        public Task<DispatchByUrgencyResult> DispatchAsync(UrgencyClass urgency, string template = "booking.reminder.upcoming") =>
            Dispatcher.HandleAsync(new DispatchByUrgencyCommand(
                Tenant, urgency, template, Recipient, "matter-1", new Dictionary<string, string>(), External), CancellationToken.None);
    }

    [Fact]
    public async Task Deadline_WithAPushDevice_RequestsThePush_AndTheTelegramFallbackBehindIt()
    {
        var rig = new Rig(hasPush: true);

        var result = await rig.DispatchAsync(UrgencyClass.Deadline);

        Assert.Equal([NotificationChannel.WebPush, NotificationChannel.Telegram], result.Requested);
        var fallback = Assert.Single(rig.Added, n => n.Channel == NotificationChannel.Telegram);
        Assert.Equal(nameof(NotificationChannel.WebPush), fallback.Parameters[NotificationParameterKeys.FallbackOf]);
        Assert.DoesNotContain(NotificationParameterKeys.FallbackOf, rig.Added.Single(n => n.Channel == NotificationChannel.WebPush).Parameters.Keys);
    }

    [Fact]
    public async Task Deadline_WithoutAPushDevice_RequestsTheFirstExternalChannelOnly()
    {
        var rig = new Rig(hasPush: false);

        var result = await rig.DispatchAsync(UrgencyClass.Deadline);

        Assert.Equal([NotificationChannel.Telegram], result.Requested);
        Assert.DoesNotContain(rig.Added, n => n.Parameters.ContainsKey(NotificationParameterKeys.FallbackOf));
    }

    // DEC-336: a muted Telegram falls to the next channel, and Email is off by default for a type that is not mandatory — so nothing is requested.
    [Fact]
    public async Task Deadline_PassesOverAChannelThePersonMuted_AndEmailIsOffUnlessSwitchedOn()
    {
        var rig = new Rig(hasPush: false);
        rig.Muted.Add(NotificationChannel.Telegram);

        var result = await rig.DispatchAsync(UrgencyClass.Deadline);

        Assert.Empty(result.Requested);
    }

    [Fact]
    public async Task Now_IsLiveInTheApp_AndPush()
    {
        var rig = new Rig(hasPush: true);

        var result = await rig.DispatchAsync(UrgencyClass.Now);

        Assert.Equal([NotificationChannel.InApp, NotificationChannel.WebPush, NotificationChannel.Telegram], result.Requested);
    }

    [Fact]
    public async Task Info_IsInTheAppOnly()
    {
        var rig = new Rig(hasPush: true);

        var result = await rig.DispatchAsync(UrgencyClass.Info);

        Assert.Equal([NotificationChannel.InApp], result.Requested);
    }

    [Fact]
    public async Task TheReflectionPrompt_NeverProducesAPush_EvenAsNow()
    {
        var rig = new Rig(hasPush: true);

        var result = await rig.DispatchAsync(UrgencyClass.Now, "attendance.class.closed");

        Assert.Equal([NotificationChannel.InApp], result.Requested);
        Assert.DoesNotContain(rig.Added, n => n.Channel == NotificationChannel.WebPush);
    }

    [Fact]
    public async Task APushRequestForTheReflectionPrompt_IsRefusedAtTheEntry()
    {
        var rig = new Rig(hasPush: true);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Request.HandleAsync(
            new RequestNotificationCommand(Tenant, NotificationChannel.WebPush, "attendance.class.closed", Recipient, "k"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Notification.PushNotAllowed, error.Message);
        Assert.Empty(rig.Added);
    }

    private static NotificationRequest Fallback(string firstChannel)
        => NotificationRequest.Create(Tenant, NotificationChannel.Telegram, "booking.reminder.upcoming", Recipient, "matter-1", true, false, null, false,
            new Dictionary<string, string> { [NotificationParameterKeys.FallbackOf] = firstChannel });

    private static INotificationFallbackStatusQuery PushIs(NotificationDeliveryStatus? status)
    {
        var query = Substitute.For<INotificationFallbackStatusQuery>();
        query.GetStatusForCorrelationAsync(Tenant, Recipient, "matter-1", NotificationChannel.WebPush, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(status));
        return query;
    }

    [Theory]
    [InlineData(NotificationDeliveryStatus.Sent, FallbackDecision.Suppress)]
    [InlineData(NotificationDeliveryStatus.Requested, FallbackDecision.Wait)]
    [InlineData(NotificationDeliveryStatus.Undeliverable, FallbackDecision.Send)]
    [InlineData(NotificationDeliveryStatus.Failed, FallbackDecision.Send)]
    [InlineData(null, FallbackDecision.Send)]
    public async Task AFallback_FollowsWhatBecameOfThePush(NotificationDeliveryStatus? pushStatus, FallbackDecision expected)
    {
        var decision = await FallbackDelivery.DecideAsync(Fallback(nameof(NotificationChannel.WebPush)), PushIs(pushStatus), CancellationToken.None);

        Assert.Equal(expected, decision);
    }

    [Fact]
    public async Task ARequestThatIsNotAFallback_IsAlwaysSent()
    {
        var plain = NotificationRequest.Create(Tenant, NotificationChannel.Telegram, "booking.reminder.upcoming", Recipient, "matter-1", true, false, null, false,
            new Dictionary<string, string>());

        var decision = await FallbackDelivery.DecideAsync(plain, PushIs(NotificationDeliveryStatus.Sent), CancellationToken.None);

        Assert.Equal(FallbackDecision.Send, decision);
    }
}
