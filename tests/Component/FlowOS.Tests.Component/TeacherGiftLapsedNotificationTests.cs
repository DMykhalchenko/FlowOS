using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Component;

// #12603 (D52-X88) — a gift order the teacher did not confirm in seven days: the buyer is told once, and reads the gift's code only from their own confirmed order.
public sealed class TeacherGiftLapsedNotificationTests
{
    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly List<NotificationRequest> _sent = [];
    private readonly ITeacherMembershipRepository _memberships = Substitute.For<ITeacherMembershipRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();

    private TeacherGiftOrder PlacedOrder()
    {
        var plan = TeacherMembershipPlan.Create(_teacher, "8 занять", 8, false, 60, 140_000, Now, PlanScope.Group, giftValidMonths: 6);
        var order = plan.OrderGift(_buyer, "Марія", null, Now);
        _memberships.FindGiftOrderAsync(order.Id, _buyer, Arg.Any<CancellationToken>()).Returns(order);
        _profiles.FindByActorAsync(_teacher, Arg.Any<CancellationToken>()).Returns(PractitionerProfile.Create(_teacher, "Олена Коваль"));
        return order;
    }

    private TeacherGiftLapsedNotificationHandler Handler()
    {
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _sent.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });
        var request = new RequestNotificationHandler(
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);
        return new TeacherGiftLapsedNotificationHandler(request, _memberships, _profiles, NullLogger<TeacherGiftLapsedNotificationHandler>.Instance);
    }

    private static OutboxMessage Closed(TeacherGiftOrder order) =>
        OutboxMessage.For(
            TenantId.Platform, typeof(TeacherGiftOrderClosed).FullName!, JsonSerializer.Serialize(order.DomainEvents.OfType<TeacherGiftOrderClosed>().Single()), Now);

    [Fact]
    public async Task ALapsedOrder_IsOneInAppRowForTheBuyer_ThatOpensTheOrder()
    {
        var order = PlacedOrder();
        order.Lapse(order.ConfirmBy.AddMinutes(1));

        await Handler().HandleAsync(Closed(order), CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal("memberships.teacher_gift_lapsed", row.TemplateKey);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal(RecipientRef.ForActor(_buyer.Value).ToString(), row.RecipientRef);
        Assert.Equal(order.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal(("Марія", "8 занять"), (row.Parameters["Name"], row.Parameters["Plan"]));
        var route = NotificationTarget.Resolve(row.TemplateKey, row.Parameters[NotificationParameterKeys.TargetRoute]);
        Assert.StartsWith("/p/", route, StringComparison.Ordinal);
        Assert.EndsWith($"/buy/{order.PlanId.Value}?order={order.Id.Value}", route, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATeachersOwnCancel_TellsNobody()
    {
        var order = PlacedOrder();
        order.Cancel(Now.AddDays(1));

        await Handler().HandleAsync(Closed(order), CancellationToken.None);

        Assert.Empty(_sent);
    }

    [Fact]
    public async Task TheBuyersRead_CarriesTheCodeOfAConfirmedOrderOnly()
    {
        var order = PlacedOrder();
        var read = new GetTeacherGiftOrderHandler(_memberships);
        var query = new GetTeacherGiftOrderQuery(order.Id, _buyer);
        Assert.Null((await read.HandleAsync(query, CancellationToken.None))!.GiftCode);

        var gift = order.ConfirmPayment(TeacherSalePaymentMethod.Transfer, GiftCode.New(), Now.AddDays(1), TimeZoneInfo.Utc);
        _memberships.FindGiftByPurchaseAsync(order.Id.Value, _buyer, Arg.Any<CancellationToken>()).Returns(gift);

        var confirmed = await read.HandleAsync(query, CancellationToken.None);

        Assert.Equal((gift.Code.Value, (DateTimeOffset?)gift.ValidUntil), (confirmed!.GiftCode, confirmed.GiftValidUntil));
    }
}
