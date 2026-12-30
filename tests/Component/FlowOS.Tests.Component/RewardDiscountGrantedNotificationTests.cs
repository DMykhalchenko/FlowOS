// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// #13818 (board InboxDiscount) — the student is told once, in the app only, that a rule of the space gave them a discount.
public sealed class RewardDiscountGrantedNotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 40, 0, TimeSpan.Zero);
    private readonly Tenant _space = Tenant.Create(TenantId.New(), "Хатха Студія", "hatha");
    private readonly Guid _client = Guid.NewGuid();
    private readonly RewardGrantId _grant = RewardGrantId.New();
    private readonly List<NotificationRequest> _sent = [];
    private readonly IDiscountCouponRepository _coupons = Substitute.For<IDiscountCouponRepository>();

    private RewardDiscountGrantedNotificationHandler Handler(bool duplicate = false)
    {
        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _sent.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(!duplicate);
            });
        var request = new RequestNotificationHandler(
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(_space.Id, Arg.Any<CancellationToken>()).Returns(_space);
        return new RewardDiscountGrantedNotificationHandler(request, _coupons, tenants, new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()), NullLogger<RewardDiscountGrantedNotificationHandler>.Instance);
    }

    private void CouponsOfTheClient(params DiscountCoupon[] coupons) =>
        _coupons.GetByClientAsync(_space.Id, _client, Arg.Any<CancellationToken>()).Returns(coupons);

    private DiscountCoupon Coupon(int percent, Guid grant) => DiscountCoupon.Issue(_space.Id, _client, percent, grant, Now);

    private OutboxMessage Message() => OutboxMessage.For(_space.Id, typeof(RuleDiscountGranted).FullName!,
        JsonSerializer.Serialize(new RuleDiscountGranted(_space.Id, _grant, GamificationSubject.OfClient(_client), RewardRuleId.New(), 10, Now)), Now);

    [Fact]
    public async Task ADiscount_IsOneInAppRowForTheClient_WithTheLastDayOfItsOwnCoupon()
    {
        CouponsOfTheClient(DiscountCoupon.Issue(_space.Id, _client, 25, Guid.NewGuid(), Now.AddDays(-30)), Coupon(10, _grant.Value));

        await Handler().HandleAsync(Message(), CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal((NotificationChannel.InApp, RecipientRef.ForClient(_client).ToString(), _grant.Value.ToString()), (row.Channel, row.RecipientRef, row.CorrelationKey));
        Assert.Equal(("10", "Хатха Студія", "10 січня"), (row.Parameters["Percent"], row.Parameters["Space"], row.Parameters["Until"]));
        Assert.Equal("/s/hatha", row.Parameters[NotificationParameterKeys.TargetRoute]);
        Assert.False(PushEventCatalog.IsPushed(row.TemplateKey));
    }

    [Fact]
    public async Task ARedelivery_IsNotAnError()
    {
        CouponsOfTheClient(Coupon(10, _grant.Value));

        await Handler(duplicate: true).HandleAsync(Message(), CancellationToken.None);

        Assert.Single(_sent);
    }

    [Fact]
    public async Task NoCouponOfThisGrant_TellsNobody()
    {
        CouponsOfTheClient(Coupon(10, Guid.NewGuid()));

        await Handler().HandleAsync(Message(), CancellationToken.None);

        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData("uk", "Знижка 10 %", "Хатха Студія · одне заняття · до 10 січня")]
    [InlineData("en", "10% off", "Хатха Студія · one class · until 10 січня")]
    public void TheRow_ReadsAsTheBoard(string culture, string bold, string light)
    {
        using var provider = new ServiceCollection().AddLogging().AddLocalization(options => options.ResourcesPath = "Resources").BuildServiceProvider();
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
        try
        {
            var shared = provider.GetRequiredService<IStringLocalizer<SharedResource>>();
            var parameters = new Dictionary<string, string> { ["Percent"] = "10", ["Space"] = "Хатха Студія", ["Until"] = "10 січня" };

            var line = NotificationEventLine.Of(RewardDiscountGrantedNotificationHandler.TemplateKey, parameters, shared);

            Assert.Equal((bold, light), (line!.Who!.Replace('\u00a0', ' '), line.What));
            Assert.Equal($"{bold} · {light}", new NotificationLabelResolver(shared, provider.GetRequiredService<IStringLocalizer<AdminResource>>())
                .Label(RewardDiscountGrantedNotificationHandler.TemplateKey, parameters).Replace('\u00a0', ' '));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }
}
