// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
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

namespace FlowOS.Tests.Component;

// D52-X39g (#11551) — the buyer is told the gift they paid for is ready: one quiet in-app row addressed to the buyer, a person, naming whom it is for, the plan and the space, whose tap opens «Мої оплати». No push,
// no e-mail, no code and nothing to the space.
public sealed class MembershipGiftReadyNotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly Tenant _space = Tenant.Create(TenantId.New(), "Простір Дихання", "breath");
    private readonly List<NotificationRequest> _sent = [];
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();

    private MembershipGift IssuedGift()
    {
        var plan = MembershipPlan.Create(_space.Id, "8 занять", 8, false, 30, 160_000, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), _buyer, "Марія", null, Now);
        var gift = purchase.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now);
        _gifts.FindAsync(gift.TenantId, gift.Id, Arg.Any<CancellationToken>()).Returns(gift);
        return gift;
    }

    private MembershipGiftIssuedNotificationHandler Handler(bool duplicate = false)
    {
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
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
        return new MembershipGiftIssuedNotificationHandler(request, _gifts, tenants, NullLogger<MembershipGiftIssuedNotificationHandler>.Instance);
    }

    private static OutboxMessage Message(MembershipGift gift)
    {
        var issued = gift.DomainEvents.OfType<MembershipGiftIssued>().Single();
        return OutboxMessage.For(gift.TenantId, typeof(MembershipGiftIssued).FullName!, JsonSerializer.Serialize(issued), Now);
    }

    [Fact]
    public async Task AnIssuedGift_IsOneInAppRowForTheBuyer_ThatOpensTheirPayments()
    {
        var gift = IssuedGift();

        await Handler().HandleAsync(Message(gift), CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal("memberships.gift_ready", row.TemplateKey);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal(RecipientRef.ForActor(_buyer.Value).ToString(), row.RecipientRef);
        Assert.Equal(gift.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal(("Марія", "8 занять", "Простір Дихання"), (row.Parameters["Name"], row.Parameters["Plan"], row.Parameters["Space"]));
        Assert.Equal("/me/payments", row.Parameters[NotificationParameterKeys.TargetRoute]);
        Assert.Equal("/me/payments", NotificationTarget.Resolve(row.TemplateKey, row.Parameters[NotificationParameterKeys.TargetRoute]));
        // The code opens the gift: nothing of the row carries it.
        Assert.DoesNotContain(row.Parameters.Values, v => v.Contains(gift.Code.Value, StringComparison.Ordinal));
        Assert.NotEqual(gift.Code.Value, row.CorrelationKey);
        // «Інфо»: nothing about it is pushed to a phone.
        Assert.False(PushEventCatalog.IsPushed(row.TemplateKey));
    }

    [Fact]
    public async Task ARedelivery_IsNotAnError()
    {
        var gift = IssuedGift();

        await Handler(duplicate: true).HandleAsync(Message(gift), CancellationToken.None);

        Assert.Single(_sent);
    }

    [Fact]
    public async Task AGiftThatIsNotThere_TellsNobody()
    {
        var gift = IssuedGift();
        var message = Message(gift);
        _gifts.FindAsync(gift.TenantId, gift.Id, Arg.Any<CancellationToken>()).Returns((MembershipGift?)null);

        await Handler().HandleAsync(message, CancellationToken.None);

        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData("uk", "Подарунок готовий · Кому: Марія · 8 занять · Простір Дихання", "Подарунок готовий")]
    [InlineData("en", "Gift ready · For: Марія · 8 занять · Простір Дихання", "Gift ready")]
    public void TheRow_ReadsAsTheOwnerWroteIt(string culture, string full, string withoutFacts)
    {
        var services = new ServiceCollection().AddLogging().AddLocalization(options => options.ResourcesPath = "Resources");
        using var provider = services.BuildServiceProvider();
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
        try
        {
            var labels = new NotificationLabelResolver(
                provider.GetRequiredService<IStringLocalizer<SharedResource>>(), provider.GetRequiredService<IStringLocalizer<AdminResource>>());
            var parameters = new Dictionary<string, string> { ["Name"] = "Марія", ["Plan"] = "8 занять", ["Space"] = "Простір Дихання" };

            Assert.Equal(full, labels.Label(MembershipGiftIssuedNotificationHandler.TemplateKey, parameters));
            Assert.Equal(withoutFacts, labels.Label(MembershipGiftIssuedNotificationHandler.TemplateKey));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }
}
