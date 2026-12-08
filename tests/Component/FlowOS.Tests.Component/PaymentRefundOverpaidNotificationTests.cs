// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X73 п. 1 (#12415) — the bank returned more than was asked: the space gets one line in «Події», in the app only.
public sealed class PaymentRefundOverpaidNotificationTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly PlatformActorId Host = new(Guid.NewGuid());

    [Fact]
    public async Task TheStudiosHost_GetsOneInAppRow_WithBothSums()
    {
        var payment = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), 30000, "Yoga class");
        var rows = new List<NotificationRequest>();

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, Tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Payment?>(payment));
        var hosts = Substitute.For<ITenantHostResolver>();
        hosts.ResolveHostActorAsync(Tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlatformActorId?>(Host));
        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                rows.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });
        var request = new RequestNotificationHandler(
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);
        var handler = new PaymentRefundOverpaidNotificationHandler(
            payments, Substitute.For<IOrderRepository>(), hosts, request, NullLogger<PaymentRefundOverpaidNotificationHandler>.Instance);

        var said = new PaymentRefundBankReturnedMore(Tenant, payment.Id, 30000, 35000, DateTimeOffset.UnixEpoch);
        await handler.HandleAsync(OutboxMessage.For(Tenant, handler.EventType, JsonSerializer.Serialize(said), DateTimeOffset.UnixEpoch), CancellationToken.None);

        var row = Assert.Single(rows);
        Assert.Equal((NotificationChannel.InApp, "payment.host_refund_overpaid", payment.Id.Value.ToString()), (row.Channel, row.TemplateKey, row.CorrelationKey));
        Assert.Equal(RecipientRef.ForActor(Host.Value).ToString(), row.RecipientRef);
        Assert.Equal("350 ₴", row.Parameters["Returned"].Replace(' ', ' '));
        Assert.Equal("300 ₴", row.Parameters["Asked"].Replace(' ', ' '));
    }

    [Fact]
    public void TheRowReads_AsTheBoardDraws()
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        try
        {
            IStringLocalizer<SharedResource> shared = new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));
            var parameters = new Dictionary<string, string> { ["Returned"] = "350 ₴", ["Asked"] = "300 ₴" };

            var line = NotificationEventLine.Of("payment.host_refund_overpaid", parameters, shared);

            Assert.Equal(("Банк", "повернув 350 ₴ замість 300 ₴"), (line!.Who, line.What));
            Assert.Equal("Банк повернув 350 ₴ замість 300 ₴.", NotificationEventLine.Body("payment.host_refund_overpaid", parameters, shared));
            Assert.Null(NotificationEventLine.Of("payment.host_refund_overpaid", null, shared));
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void TheRowOpensPayments() =>
        Assert.Equal("/me/feed?group=payments", NotificationTarget.Resolve("payment.host_refund_overpaid", null));
}
