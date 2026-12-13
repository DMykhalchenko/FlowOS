// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// D50-E9 (#7678): the person whose booking the space proposes to move gets a push and a Telegram message, naming the proposer and both times.
public sealed class BookingTransferProposedNotificationTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset From = new(2099, 6, 10, 16, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2099, 6, 14, 16, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studio = TenantId.New();
    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly PlatformActorId _host = PlatformActorId.New();
    private readonly List<NotificationRequest> _sent = [];

    private ScheduleSlot Class(DateTimeOffset start)
    {
        var slot = ScheduleSlot.Create(_studio, "Вечірня віньяса", new TimeRange(start, start.AddHours(1)), 10, "yoga", HallId.New());
        slot.OpenBooking();
        return slot;
    }

    private async Task HandleAsync(bool device, bool stillOpen = true)
    {
        var from = Class(From);
        var to = Class(To);
        var subject = BookingSubject.OfActor(_person);
        var original = BookingAggregate.Create(
            _studio, ClientId.New(), new BookingSlotId(from.Id.Value), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: From, nowUtc: Now);
        var proposal = BookingAggregate.ProposeTransfer(
            _host, _person, subject, original.Id, From, _studio, new BookingSlotId(to.Id.Value), false, true, To, Now);
        if (!stillOpen)
            proposal.DeclineTransferProposal(Now.AddHours(1));

        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindTransferProposalAsync(proposal.Id, Arg.Any<CancellationToken>()).Returns(proposal);
        bookings.GetByIdsAsync(Arg.Any<IReadOnlyCollection<BookingId>>(), Arg.Any<CancellationToken>()).Returns([original]);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(from.Id, Arg.Any<CancellationToken>()).Returns(from);
        slots.FindByIdAsync(to.Id, Arg.Any<CancellationToken>()).Returns(to);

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

        var handler = new BookingTransferProposedNotificationHandler(
            bookings, slots, Substitute.For<IPractitionerProfileRepository>(), HostReachability.For(_person, true), request,
            new HostPushRequester(request, PushDevices.For(device ? _person : null), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
            new StudioTime(new ConfigurationBuilder().Build()), new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance)),
            NullLogger<BookingTransferProposedNotificationHandler>.Instance);

        var domainEvent = new BookingTransferProposed(
            _studio, proposal.Id, proposal.SlotId, original.Id, subject, _person, _host, Now.AddDays(8), Now);
        await handler.HandleAsync(OutboxMessage.For(_studio, typeof(BookingTransferProposed).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);
    }

    [Fact]
    public async Task AProposal_ReachesThePersonByTelegramAndPush_HoweverFarTheClassIs()
    {
        await HandleAsync(device: true);

        Assert.Equal([NotificationChannel.Telegram, NotificationChannel.WebPush], _sent.Select(s => s.Channel).ToList());
        Assert.All(_sent, s =>
        {
            Assert.Equal("booking.transfer_proposed", s.TemplateKey);
            Assert.Equal(RecipientRef.ForActor(_person.Value).ToString(), s.RecipientRef);
            Assert.Equal("Вечірня віньяса", s.Parameters["ClassName"]);
            Assert.False(string.IsNullOrWhiteSpace(s.Parameters["Proposer"]));
            Assert.NotEqual(s.Parameters["From"], s.Parameters["To"]);
        });
    }

    [Fact]
    public async Task WithoutADevice_OnlyTelegramIsAsked()
    {
        await HandleAsync(device: false);

        Assert.Equal(NotificationChannel.Telegram, Assert.Single(_sent).Channel);
    }

    [Fact]
    public async Task AnAnsweredProposal_TellsNobody()
    {
        await HandleAsync(device: true, stillOpen: false);

        Assert.Empty(_sent);
    }
}
