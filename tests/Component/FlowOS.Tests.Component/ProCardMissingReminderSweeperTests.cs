// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Attendance;
using FlowOS.Web.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12093 / DEC-429 — the one reminder before Pro ends for lack of a card: to every host of the space, once.
public sealed class ProCardMissingReminderSweeperTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 11, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EndsAt = new(2027, 1, 14, 8, 0, 0, TimeSpan.Zero);

    private readonly List<NotificationRequest> _requested = [];

    [Fact]
    public async Task EveryHostOfTheSpace_IsRemindedOnce_HoweverOftenTheSweepRuns()
    {
        var owner = PlatformActorId.New();
        var administrator = PlatformActorId.New();
        var sweeper = Sweeper(SubscriptionSubject.Studio(TenantId.New()), owner, administrator);

        var first = await sweeper.SweepAsync(CancellationToken.None);
        // The dispatcher has sent them by the next hourly tick: only a one-shot template stays a duplicate then (#5719).
        _requested.ForEach(r => r.MarkSent("attempt-1", "msg-1", Now));
        var second = await sweeper.SweepAsync(CancellationToken.None);

        Assert.Equal(6, first);
        Assert.Equal(0, second);
        Assert.Equal(6, _requested.Count);
        Assert.All(_requested, r => Assert.Equal(SubscriptionNotificationTemplateKeys.CardMissing, r.TemplateKey));
        Assert.All(_requested, r => Assert.Equal("14 січня", r.Parameters["EndsAt"]));
        Assert.All(_requested, r => Assert.Equal("/admin/settings?active=subscription", r.Parameters[NotificationParameterKeys.TargetRoute]));
        Assert.Equal(3, _requested.Count(r => r.RecipientRef == $"actor:{owner.Value}"));
        Assert.Equal(3, _requested.Count(r => r.RecipientRef == $"actor:{administrator.Value}"));
    }

    [Fact]
    public async Task APersonsOwnSubscription_IsNotReminded()
    {
        var sweeper = Sweeper(SubscriptionSubject.Practitioner(PlatformActorId.New()), PlatformActorId.New());

        Assert.Equal(0, await sweeper.SweepAsync(CancellationToken.None));
    }

    private ProCardMissingReminderSweeper Sweeper(SubscriptionSubject subject, params PlatformActorId[] hosts)
    {
        var card = BillingPaymentMethod.Save(
            subject, BillingProvider.LiqPay, new RecurringToken("token"), "hash", new CardDisplay("visa", "4242"), Now.AddDays(-30));
        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-45), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(card.Id, Now.AddDays(-31));
        sub.Activate(Now.AddDays(-28), EndsAt);
        card.Revoke(Now.AddDays(-1));

        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindCardedEndingBetweenAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Subscription>>([sub]));
        var cards = Substitute.For<IBillingPaymentMethodRepository>();
        cards.FindByIdAsync(card.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<BillingPaymentMethod?>(card));
        var lister = Substitute.For<ITenantHostLister>();
        lister.ListHostActorsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PlatformActorId>>(hosts));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(),
            Arg.Any<string>(), Arg.Any<CancellationToken>())
            // Mirrors NotificationRepository.ExistsForCorrelationAsync: any row of a one-shot template, otherwise only one still Requested.
            .Returns(call => _requested.Any(r =>
                r.RecipientRef == call.ArgAt<string>(1)
                && r.CorrelationKey == call.ArgAt<string>(2)
                && r.Channel == call.ArgAt<NotificationChannel>(3)
                && (r.Channel == NotificationChannel.InApp || OneShotReminderTemplates.Contains(call.ArgAt<string>(4))
                    || r.Status == NotificationDeliveryStatus.Requested)));
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _requested.Add(call.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });
        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            new Clock());

        return new ProCardMissingReminderSweeper(
            new ListCardlessProEndsHandler(subscriptions, cards, new Clock()), lister, request,
            NullLogger<ProCardMissingReminderSweeper>.Instance);
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
