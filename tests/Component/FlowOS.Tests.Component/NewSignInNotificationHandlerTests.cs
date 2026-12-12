// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12717 / DEC-337 item 5 — the notice of a sign-in from a new device: the letter when the account has a CONFIRMED address, otherwise «Вхідні» and a push (when a device is there for it); never both families.
public sealed class NewSignInNotificationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private static FlowOSUser Account(bool confirmedEmail)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671234567"));
        if (confirmedEmail)
        {
            user.Email = "person@example.com";
            user.EmailConfirmed = true;
        }

        return user;
    }

    private static (NewSignInNotificationHandler Handler, List<NotificationRequest> Attempted) Build(FlowOSUser account, int devices, bool duplicate = false)
    {
        var attempted = new List<NotificationRequest>();
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci => { attempted.Add(ci.ArgAt<NotificationRequest>(0)); return Task.FromResult(!duplicate); });
        var request = new RequestNotificationHandler(
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);

        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(Arg.Any<string>()).Returns(account);

        var subscriptions = Substitute.For<IPushSubscriptionRepository>();
        subscriptions.GetByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Enumerable.Range(0, devices).Select(i => PushSubscription.Register(new PlatformActorId(account.Id), $"https://push.example/{i}", "p", "a", null, Now)).ToList());

        var localizer = new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

        return (new NewSignInNotificationHandler(
            request, users, subscriptions, new StudioTime(new ConfigurationBuilder().Build()), localizer, NullLogger<NewSignInNotificationHandler>.Instance), attempted);
    }

    private static OutboxMessage Message(Guid actor, string label = "Chrome · Windows", SignInWay way = SignInWay.Google)
    {
        var e = new NewSignInDetected(new PlatformActorId(actor), label, way, Now);
        return OutboxMessage.For(null, e.GetType().FullName!, JsonSerializer.Serialize(e), Now);
    }

    [Fact]
    public async Task AnAccountWithAConfirmedAddress_IsTold_ByLetterOnly_AndNoPush()
    {
        var account = Account(confirmedEmail: true);
        var (handler, attempted) = Build(account, devices: 2);

        await handler.HandleAsync(Message(account.Id), CancellationToken.None);

        var letter = Assert.Single(attempted);
        Assert.Equal(NotificationChannel.Email, letter.Channel);
        Assert.Equal(NewSignInNotificationHandler.TemplateKey, letter.TemplateKey);
        Assert.Equal($"actor:{account.Id}", letter.RecipientRef);
        Assert.Equal("person@example.com", letter.Parameters["DeliveredTo"]);
        Assert.Equal("Chrome · Windows", letter.Parameters["Device"]);
        Assert.Equal(NewSignInNotificationHandler.SecurityRoute, letter.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task AnAccountWithNoConfirmedAddress_IsTold_InTheInbox_AndByPush_WhenItHasADevice()
    {
        var account = Account(confirmedEmail: false);
        var (handler, attempted) = Build(account, devices: 1);

        await handler.HandleAsync(Message(account.Id), CancellationToken.None);

        Assert.Equal([NotificationChannel.InApp, NotificationChannel.WebPush], attempted.Select(a => a.Channel).ToArray());
        Assert.All(attempted, a => Assert.Equal($"actor:{account.Id}", a.RecipientRef));
    }

    [Fact]
    public async Task AnAccountWithNoConfirmedAddress_AndNoDevice_GetsTheInboxRowOnly()
    {
        var account = Account(confirmedEmail: false);
        var (handler, attempted) = Build(account, devices: 0);

        await handler.HandleAsync(Message(account.Id), CancellationToken.None);

        Assert.Equal(NotificationChannel.InApp, Assert.Single(attempted).Channel);
    }

    [Fact]
    public async Task AnAddressTypedAndNeverConfirmed_GetsNoLetter()
    {
        var account = Account(confirmedEmail: false);
        account.Email = "typed@example.com";
        var (handler, attempted) = Build(account, devices: 0);

        await handler.HandleAsync(Message(account.Id), CancellationToken.None);

        Assert.DoesNotContain(attempted, a => a.Channel == NotificationChannel.Email);
    }

    [Fact]
    public async Task AReplayOfTheSameEvent_IsNotAnError()
    {
        var account = Account(confirmedEmail: true);
        var (handler, _) = Build(account, devices: 0, duplicate: true);

        var thrown = await Record.ExceptionAsync(() => handler.HandleAsync(Message(account.Id), CancellationToken.None));

        Assert.Null(thrown);
    }

    [Fact]
    public async Task ADeviceWithNoName_ReadsAsAnUnknownDevice_AndTheWayIsNamed_InUkrainian()
    {
        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        try
        {
            var account = Account(confirmedEmail: true);
            var (handler, attempted) = Build(account, devices: 0);

            await handler.HandleAsync(Message(account.Id, label: string.Empty, way: SignInWay.EmailAndPassword), CancellationToken.None);

            var letter = Assert.Single(attempted);
            Assert.Equal("невідомий пристрій", letter.Parameters["Device"]);
            Assert.Equal("e-mail і пароль", letter.Parameters["Way"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task AnEventWithNoPerson_IsAnUnreadablePayload()
    {
        var (handler, _) = Build(Account(true), devices: 0);
        var message = OutboxMessage.For(null, typeof(NewSignInDetected).FullName!, "{}", Now);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(message, CancellationToken.None));
    }
}
