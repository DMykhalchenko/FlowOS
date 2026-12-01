// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11645 — a confirmed hall rental tells the teacher, in the app, that the rental they asked for is confirmed, with its window and the price taken at confirmation. It is the only thing a confirmation says: nothing asks them to accept or
// decline (that was the offer notification of the lease the confirmation creates, which no longer fires — HallRentalRequestTests).
public sealed class HallRentalConfirmedNotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);   // 10:00 in Kyiv in December

    private readonly Tenant _space = Tenant.Create(TenantId.New(), "Простір Дихання", "breath");
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly List<NotificationRequest> _sent = [];

    private HallRentalConfirmedNotificationHandler Handler(bool duplicate = false)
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
        return new HallRentalConfirmedNotificationHandler(request, tenants, new StudioTime(new ConfigurationBuilder().Build()), NullLogger<HallRentalConfirmedNotificationHandler>.Instance);
    }

    private (HallRentalRequest Request, OutboxMessage Message) Confirmed(long priceKopecks)
    {
        var request = HallRentalRequest.Request(_space.Id, _teacher, Guid.NewGuid(), Start, Start.AddMinutes(90), 24, Now);
        request.Confirm(priceKopecks, HostLeaseId.New(), Now);
        var confirmed = request.DomainEvents.OfType<HallRentalConfirmed>().Single();
        return (request, OutboxMessage.For(_space.Id, typeof(HallRentalConfirmed).FullName!, JsonSerializer.Serialize(confirmed), Now));
    }

    [Fact]
    public async Task AConfirmedRental_IsOneInAppRowForTheTeacher_WithTheWindowAndThePrice()
    {
        var (request, message) = Confirmed(priceKopecks: 52_500);

        await Handler().HandleAsync(message, CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal("lease.rental_confirmed", row.TemplateKey);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal(RecipientRef.ForActor(_teacher.Value).ToString(), row.RecipientRef);
        Assert.Equal(request.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal("Простір Дихання", row.Parameters["Name"]);
        Assert.Equal("10.12.2026 10:00–11:30", row.Parameters["Window"]);
        Assert.Contains("525", row.Parameters["Price"]);
        Assert.DoesNotContain("безкоштовно", row.Parameters["Price"], StringComparison.OrdinalIgnoreCase);
        Assert.False(PushEventCatalog.IsPushed(row.TemplateKey));
    }

    // D52-X45 (#11646): the notification leads to the class of the rented time — the wizard with the space, the hall, the start and the length of THIS request.
    [Fact]
    public async Task TheStoredDestination_IsTheWizardPrefilledWithTheRentedTime()
    {
        var (request, message) = Confirmed(priceKopecks: 52_500);

        await Handler().HandleAsync(message, CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal(HallRentalPrefill.Href(_space.Id.Value, request.HallId, Start, 90), row.Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task APriceOfZero_IsSaidAsFree_NotAsAFieldNobodyFilled()
    {
        var (_, message) = Confirmed(priceKopecks: 0);

        await Handler().HandleAsync(message, CancellationToken.None);

        Assert.Equal("безкоштовно", Assert.Single(_sent).Parameters["Price"].ToLowerInvariant());
    }

    [Fact]
    public async Task ARedelivery_IsNotAnError()
    {
        var (_, message) = Confirmed(priceKopecks: 52_500);

        await Handler(duplicate: true).HandleAsync(message, CancellationToken.None);

        Assert.Single(_sent);
    }
}
