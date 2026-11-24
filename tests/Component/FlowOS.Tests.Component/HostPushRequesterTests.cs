// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X25 (#11364) — the studio side is pushed for a booking and a payment, to a person who has a device and only to them.
public sealed class HostPushRequesterTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly IReadOnlyDictionary<string, string> NoParameters = new Dictionary<string, string>();

    private static (HostPushRequester Requester, List<NotificationRequest> Attempted) Build(bool hasDevice, bool pushMuted = false)
    {
        var attempted = new List<NotificationRequest>();
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                attempted.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            MutedPush(pushMuted),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var subscriptions = Substitute.For<IPushSubscriptionRepository>();
        IReadOnlyList<PushSubscription> devices = hasDevice
            ? [PushSubscription.Register(Actor, "https://push.example.net/a", "key", "auth", "phone", new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero))]
            : [];
        subscriptions.GetByActorAsync(Actor, Arg.Any<CancellationToken>()).Returns(Task.FromResult(devices));

        return (new HostPushRequester(request, subscriptions, TimeProvider.System, NullLogger<HostPushRequester>.Instance), attempted);
    }

    private static IPlatformNotificationPreferenceRepository MutedPush(bool muted)
    {
        var preferences = ExplicitEmailOptIn.PlatformPreferences();
        if (muted)
            preferences.FindAsync(Arg.Any<PlatformActorId>(), Arg.Any<string>(), NotificationChannel.WebPush, Arg.Any<CancellationToken>())
                .Returns(ci => PlatformNotificationPreference.Create(ci.ArgAt<PlatformActorId>(0), ci.ArgAt<string>(1), NotificationChannel.WebPush, isEnabled: false, isMandatory: false));
        return preferences;
    }

    // D52-X26: any type can be switched off for push — also a Transactional one (a cancellation, a payment debt), whose other channels stay on.
    [Theory]
    [InlineData("booking.participant_cancelled", EventRelation.Attends)]
    [InlineData("booking.host_notified", EventRelation.Leads)]
    public async Task APushThePersonSwitchedOff_IsNotRequested_ForAnyType(string key, EventRelation relation)
    {
        var (requester, attempted) = Build(hasDevice: true, pushMuted: true);

        Assert.False(await requester.RequestAsync(Tenant, key, relation, Actor, "c1", NoParameters, false, TimeProvider.System.GetUtcNow().AddHours(2), CancellationToken.None));
        Assert.Empty(attempted);
    }

    [Theory]
    [InlineData("booking.host_notified", EventRelation.Leads)]
    [InlineData("booking.host_notified", EventRelation.Hosts)]
    [InlineData("payment.host_received", EventRelation.Hosts)]
    public async Task APushedMatter_WithADevice_RequestsOneWebPush(string key, EventRelation relation)
    {
        var (requester, attempted) = Build(hasDevice: true);

        var requested = await requester.RequestAsync(Tenant, key, relation, Actor, "c1", NoParameters, isRequeue: false, CancellationToken.None);

        Assert.True(requested);
        var row = Assert.Single(attempted);
        Assert.Equal(NotificationChannel.WebPush, row.Channel);
        Assert.Equal(key, row.TemplateKey);
        Assert.Equal($"actor:{Actor.Value}", row.RecipientRef);
    }

    [Fact]
    public async Task APersonWithNoDevice_GetsNoPushRow()
    {
        var (requester, attempted) = Build(hasDevice: false);

        Assert.False(await requester.RequestAsync(Tenant, "booking.host_notified", EventRelation.Leads, Actor, "c1", NoParameters, false, CancellationToken.None));
        Assert.Empty(attempted);
    }

    [Theory]
    [InlineData("attendance.class.closed", EventRelation.Leads)]
    [InlineData("booking.host_notified", EventRelation.Attends)]
    [InlineData("some.unregistered.key", EventRelation.Hosts)]
    public async Task ANeverPushedKeyOrARelationThatDoesNotReceiveIt_GetsNoPushRow(string key, EventRelation relation)
    {
        var (requester, attempted) = Build(hasDevice: true);

        Assert.False(await requester.RequestAsync(Tenant, key, relation, Actor, "c1", NoParameters, false, CancellationToken.None));
        Assert.Empty(attempted);
    }

    [Theory]
    [InlineData("booking.class_new_time", 23, true)]
    [InlineData("booking.class_new_time", 48, false)]
    [InlineData("booking.participant_cancelled", 2, true)]
    [InlineData("booking.participant_cancelled", 72, false)]
    public async Task AStudentChangeOrCancellation_PushesOnlyWhenTheClassIsWithin24Hours(string key, int hoursToClass, bool pushed)
    {
        var (requester, attempted) = Build(hasDevice: true);

        var requested = await requester.RequestAsync(
            Tenant, key, EventRelation.Attends, Actor, "c1", NoParameters, isRequeue: false, TimeProvider.System.GetUtcNow().AddHours(hoursToClass), CancellationToken.None);

        Assert.Equal(pushed, requested);
        Assert.Equal(pushed ? 1 : 0, attempted.Count);
    }

    [Fact]
    public async Task AChangeOfAClassWithNoKnownStart_IsNotPushed()
    {
        var (requester, attempted) = Build(hasDevice: true);

        Assert.False(await requester.RequestAsync(Tenant, "booking.class_new_time", EventRelation.Attends, Actor, "c1", NoParameters, false, CancellationToken.None));
        Assert.Empty(attempted);
    }

    [Fact]
    public void APushCarriesNoPersonsName()
    {
        var parameters = new Dictionary<string, string>
        {
            ["Name"] = "Payer",
            ["Leader"] = "New",
            ["PreviousLeader"] = "Old",
            [NotificationParameterKeys.SubjectClientId] = "x",
            ["ClassName"] = "Yoga",
        };

        var pushed = HostPushRequester.WithoutPersonNames(parameters);

        Assert.Equal(["ClassName"], pushed.Keys);
    }

    [Fact]
    public async Task AStudentPaymentReminder_PushesWithoutAClass()
    {
        var (requester, attempted) = Build(hasDevice: true);

        Assert.True(await requester.RequestAsync(Tenant, "payment.client_payment_reminder", EventRelation.Attends, Actor, "c1", NoParameters, false, CancellationToken.None));
        Assert.Single(attempted);
    }
}
