// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #8685 — a person's account was deleted: notifications anonymised in place, the rest erased.
public sealed class ErasePersonNotificationsHandlerTests
{
    private static readonly PlatformActorId Person = PlatformActorId.New();
    private static readonly string PersonRef = $"actor:{Person.Value}";
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly INotificationErasureStore _notifications = Substitute.For<INotificationErasureStore>();
    private readonly IActionItemRepository _items = Substitute.For<IActionItemRepository>();
    private readonly IPushSubscriptionRepository _push = Substitute.For<IPushSubscriptionRepository>();
    private readonly IDevicePushTokenRepository _deviceTokens = Substitute.For<IDevicePushTokenRepository>();
    private readonly INotificationPreferenceRepository _tenantPrefs = Substitute.For<INotificationPreferenceRepository>();
    private readonly IPlatformNotificationPreferenceRepository _platformPrefs = Substitute.For<IPlatformNotificationPreferenceRepository>();
    private readonly IQuietHoursRepository _quiet = Substitute.For<IQuietHoursRepository>();
    private readonly IDigestPreferenceRepository _digest = Substitute.For<IDigestPreferenceRepository>();
    private readonly IHiddenBannerRepository _hidden = Substitute.For<IHiddenBannerRepository>();
    private readonly ICountdownPreferenceRepository _countdown = Substitute.For<ICountdownPreferenceRepository>();
    private readonly ErasePersonNotificationsHandler _handler;

    public ErasePersonNotificationsHandlerTests()
    {
        _notifications.GetErasableByRecipientAsync(PersonRef, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[]);
        _items.GetByRecipientAcrossTenantsAsync(PersonRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[]);
        _push.GetByActorAsync(Person, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PushSubscription>)[]);
        _deviceTokens.GetByActorAsync(Person, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DevicePushToken>)[]);
        _tenantPrefs.GetByRecipientAcrossTenantsAsync(PersonRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationPreference>)[]);
        _platformPrefs.GetByActorAsync(Person, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PlatformNotificationPreference>)[]);
        _hidden.GetByActorAsync(Person, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PlatformHiddenBanner>)[]);
        _handler = new ErasePersonNotificationsHandler(_notifications, _items, _push, _deviceTokens, _tenantPrefs, _platformPrefs, _quiet, _digest, _hidden, _countdown);
    }

    private Task RunAsync() => _handler.HandleAsync(new ErasePersonNotificationsCommand(Person), CancellationToken.None);

    private static NotificationRequest SentRow()
    {
        var row = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "booking.host_notified", PersonRef, "c1", true, false);
        row.MarkSent("a1", "provider-1", Now);
        return row;
    }

    [Fact]
    public async Task Handle_RemovesTheNativeShellDeviceTokensOfThePerson()
    {
        var token = DevicePushToken.Register(Person, Guid.NewGuid(), DevicePushTokenProvider.Fcm, "fcm-token", Now);
        _deviceTokens.GetByActorAsync(Person, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<DevicePushToken>)[token]);

        await RunAsync();

        await _deviceTokens.Received(1).RemoveAsync(token, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_NothingHeld_IsANoOp()
    {
        await RunAsync();

        await _items.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
        await _push.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
        await _notifications.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_Notifications_AreAnonymisedInBatchesUntilNoneIsLeft()
    {
        var first = new[] { SentRow(), SentRow() };
        var second = new[] { SentRow() };
        _notifications.GetErasableByRecipientAsync(PersonRef, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationRequest>)first, (IReadOnlyList<NotificationRequest>)second, (IReadOnlyList<NotificationRequest>)[]);

        await RunAsync();

        Assert.All(first.Concat(second), n => Assert.StartsWith("erased:", n.RecipientRef));
        await _notifications.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A batch the query should never have returned must not spin the loop for ever.
    [Fact]
    public async Task Handle_ABatchNothingInWhichCanBeErased_StopsInsteadOfLooping()
    {
        var inFlight = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "account.deleted", PersonRef, "c2", true, false);
        _notifications.GetErasableByRecipientAsync(PersonRef, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<NotificationRequest>)[inFlight]);

        await RunAsync();

        Assert.Equal(PersonRef, inFlight.RecipientRef);
        await _notifications.Received(1).GetErasableByRecipientAsync(PersonRef, Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ActionItemsAndPushSubscriptions_AreErased()
    {
        var item = ActionItem.Create(
            TenantId.New(), ActionItemRecipient.From(RecipientRef.ForActor(Person.Value)), ActionItemType.MarkAttendance,
            ActionItemSubjectKind.Occurrence, Guid.NewGuid(), Now, Now);
        var device = PushSubscription.Register(Person, "https://push.example.com/a", "p", "a", null, Now);
        _items.GetByRecipientAcrossTenantsAsync(PersonRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[item]);
        _push.GetByActorAsync(Person, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PushSubscription>)[device]);

        await RunAsync();

        await _items.Received(1).RemoveAsync(item, Arg.Any<CancellationToken>());
        await _push.Received(1).RemoveAsync(device, Arg.Any<CancellationToken>());
        await _items.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_PreferencesOfEveryShape_AreErased()
    {
        var tenantPref = NotificationPreference.Create(
            TenantId.New(), PersonRef, "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false);
        var platformPref = PlatformNotificationPreference.Create(Person, "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: false);
        var quiet = PlatformQuietHours.Create(Person, isEnabled: true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");
        var digest = PlatformDigestPreference.Create(Person, DigestCadence.Daily);
        _tenantPrefs.GetByRecipientAcrossTenantsAsync(PersonRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationPreference>)[tenantPref]);
        _platformPrefs.GetByActorAsync(Person, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PlatformNotificationPreference>)[platformPref]);
        _quiet.FindAsync(Person, Arg.Any<CancellationToken>()).Returns(quiet);
        _digest.FindAsync(Person, Arg.Any<CancellationToken>()).Returns(digest);

        await RunAsync();

        await _tenantPrefs.Received(1).RemoveRangeAsync(Arg.Is<IReadOnlyList<NotificationPreference>>(l => l.Contains(tenantPref)), Arg.Any<CancellationToken>());
        await _platformPrefs.Received(1).RemoveRangeAsync(Arg.Is<IReadOnlyList<PlatformNotificationPreference>>(l => l.Contains(platformPref)), Arg.Any<CancellationToken>());
        await _quiet.Received(1).RemoveAsync(quiet, Arg.Any<CancellationToken>());
        await _digest.Received(1).RemoveAsync(digest, Arg.Any<CancellationToken>());
    }
}
