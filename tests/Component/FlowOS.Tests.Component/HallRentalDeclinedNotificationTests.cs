// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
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

// #13163 (board EventDetailRentalDeclined, D18-H7) — a refused hall rental tells the teacher, in the app, that the rental they asked for was refused, with its window and a way on to another hall. The mirror of
// HallRentalConfirmedNotificationTests; no price, nothing was taken.
public sealed class HallRentalDeclinedNotificationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);   // 10:00 in Kyiv in December

    private readonly Tenant _space = Tenant.Create(TenantId.New(), "Простір Дихання", "breath");
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly List<NotificationRequest> _sent = [];

    private HallRentalDeclinedNotificationHandler Handler(HallRentalRequest? stored, bool duplicate = false)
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
        var requests = Substitute.For<IHallRentalRequestRepository>();
        requests.FindAsync(_space.Id, Arg.Any<HallRentalRequestId>(), Arg.Any<CancellationToken>()).Returns(stored);
        return new HallRentalDeclinedNotificationHandler(
            request, tenants, requests, new StudioTime(new ConfigurationBuilder().Build()), NullLogger<HallRentalDeclinedNotificationHandler>.Instance);
    }

    private (HallRentalRequest Request, OutboxMessage Message) Declined()
    {
        var request = HallRentalRequest.Request(_space.Id, _teacher, Guid.NewGuid(), Start, Start.AddMinutes(90), 24, Now);
        request.Decline("declined", Now);
        var declined = request.DomainEvents.OfType<HallRentalDeclined>().Single();
        return (request, OutboxMessage.For(_space.Id, typeof(HallRentalDeclined).FullName!, JsonSerializer.Serialize(declined), Now));
    }

    [Fact]
    public async Task ARefusedRental_IsOneInAppRowForTheTeacher_WithTheWindowAndNoPrice()
    {
        var (request, message) = Declined();

        await Handler(request).HandleAsync(message, CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal("lease.rental_declined", row.TemplateKey);
        Assert.Equal(NotificationChannel.InApp, row.Channel);
        Assert.Equal(RecipientRef.ForActor(_teacher.Value).ToString(), row.RecipientRef);
        Assert.Equal(request.Id.Value.ToString(), row.CorrelationKey);
        Assert.Equal("Простір Дихання", row.Parameters["Name"]);
        Assert.Equal("10.12.2026 10:00–11:30", row.Parameters["Window"]);
        Assert.False(row.Parameters.ContainsKey("Price"));
        Assert.False(PushEventCatalog.IsPushed(row.TemplateKey));
    }

    [Fact]
    public async Task TheStoredDestination_IsTheSearchForAnotherHall()
    {
        var (request, message) = Declined();

        await Handler(request).HandleAsync(message, CancellationToken.None);

        Assert.Equal("/practitioner/find-hall", Assert.Single(_sent).Parameters[NotificationParameterKeys.TargetRoute]);
    }

    [Fact]
    public async Task ARequestThatCannotBeRead_StillTellsTheTeacher_WithoutAWindow()
    {
        var (_, message) = Declined();

        await Handler(stored: null).HandleAsync(message, CancellationToken.None);

        var row = Assert.Single(_sent);
        Assert.Equal("Простір Дихання", row.Parameters["Name"]);
        Assert.False(row.Parameters.ContainsKey("Window"));
    }

    [Fact]
    public async Task ARedelivery_IsNotAnError()
    {
        var (request, message) = Declined();

        await Handler(request, duplicate: true).HandleAsync(message, CancellationToken.None);

        Assert.Single(_sent);
    }
}
