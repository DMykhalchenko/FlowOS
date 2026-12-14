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

// #12603 (D52-X88) — a teacher's gift activated: its buyer is told once, in the app, with the teacher where a space's gift names the space.
public sealed class TeacherGiftActivatedNotificationTests
{
    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly List<NotificationRequest> _sent = [];
    private readonly ITeacherMembershipRepository _memberships = Substitute.For<ITeacherMembershipRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();

    private TeacherGiftActivatedNotificationHandler Handler()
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
        return new TeacherGiftActivatedNotificationHandler(request, _memberships, _profiles, NullLogger<TeacherGiftActivatedNotificationHandler>.Instance);
    }

    [Fact]
    public async Task TheBuyerIsToldOnce_InTheApp_ByTheRecipientsNameAndTheTeacher()
    {
        var plan = TeacherMembershipPlan.Create(_teacher, "8 занять", 8, false, 60, 140_000, Now, PlanScope.Group, giftValidMonths: 6);
        var order = plan.OrderGift(_buyer, "Марія", null, Now);
        var gift = order.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Now, TimeZoneInfo.Utc);
        gift.Activate(PlatformActorId.New(), MembershipId.New(), Now.AddDays(1));
        _memberships.GetGiftsInvolvingAsync(_teacher, Arg.Any<CancellationToken>()).Returns([gift]);
        _profiles.FindByActorAsync(_teacher, Arg.Any<CancellationToken>()).Returns(PractitionerProfile.Create(_teacher, "Олена Коваль"));
        var activated = gift.DomainEvents.OfType<TeacherMembershipGiftActivated>().Single();

        await Handler().HandleAsync(
            OutboxMessage.For(TenantId.Platform, typeof(TeacherMembershipGiftActivated).FullName!, JsonSerializer.Serialize(activated), Now), CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal(("memberships.gift_activated", NotificationChannel.InApp), (row.TemplateKey, row.Channel));
        Assert.Equal(RecipientRef.ForActor(_buyer.Value).ToString(), row.RecipientRef);
        Assert.Equal(gift.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal(("Марія", "8 занять", "Олена Коваль"), (row.Parameters["Name"], row.Parameters["Plan"], row.Parameters["Space"]));
    }
}
