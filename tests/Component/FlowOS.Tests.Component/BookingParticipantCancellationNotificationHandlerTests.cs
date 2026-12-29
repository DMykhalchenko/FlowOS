using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6553 — the fourth subscriber to BookingCancelled, and the first one addressed to the person the booking
// was FOR rather than to the studio side. Two things are under test: the reason-code classification (which
// codes must stay silent because the participant already knows, or nothing was decided at all) and the
// dual-subject resolution (Client, tenant-scoped, vs PlatformActor, a venue-less booking's own subject —
// DEC-119/#6311), since a bug in either silently drops a person who needed to be told their booking is gone.
public sealed class BookingParticipantCancellationNotificationHandlerTests
{
    private static (BookingParticipantCancellationNotificationHandler Handler, List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, IReadOnlyDictionary<string, string> Parameters)> Attempted)
        Build(Func<NotificationChannel, bool> tryAddSucceeds, Client? client, bool telegramBound = true, ScheduleSlot? slot = null, Hall? hall = null, bool device = false, FamilyAddressee? family = null)
    {
        var attempted = new List<(NotificationChannel, string, string, IReadOnlyDictionary<string, string>)>();

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(client));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(slot));
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(slot));

        var halls = Substitute.For<IHallRepository>();
        halls.FindAsync(Arg.Any<HallId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(hall));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                attempted.Add((request.Channel, request.RecipientRef, request.TemplateKey, request.Parameters));
                return Task.FromResult(tryAddSucceeds(request.Channel));
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var handler = new BookingParticipantCancellationNotificationHandler(
            request,
            clients,
            HostReachability.For(client?.LinkedActorId, telegramBound),
            slots,
            halls,
            new StudioTime(new ConfigurationBuilder().Build()),
            RealLocalizer(),
            new HostPushRequester(request, PushDevices.For(device ? client?.LinkedActorId : null), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
            NullLogger<BookingParticipantCancellationNotificationHandler>.Instance,
            family: family);

        return (handler, attempted);
    }

    // #13694 — the cancelled class of a child is told to the owner of the family membership.
    [Fact]
    public async Task HandleAsync_AChildsBooking_IsToldToTheOwner_WithTheChildNamed()
    {
        var tenantId = TenantId.New();
        var owner = Client.Create(tenantId, "Olena", "Koval", "owner@example.test", gdprConsentGiven: true);
        var child = Client.Create(tenantId, "Marko", "Koval", gdprConsentGiven: true);
        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(owner.Id, tenantId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Client?>(owner));
        var family = new FamilyAddressee(FamilyMemberships.Of(tenantId, owner, child), clients, Substitute.For<FlowOS.Modules.Booking.Application.Queries.IBookingRepository>());
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(DateTimeOffset.UnixEpoch.AddYears(100), DateTimeOffset.UnixEpoch.AddYears(100).AddHours(1)), 10, "yoga", HallId.New());
        var (handler, attempted) = Build(_ => true, child, slot: slot, family: family);

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), child.Id.Value, slot.Id.Value, "host_added_in_error"), CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal($"client:{owner.Id.Value}", attempt.RecipientRef);
        Assert.Equal("Yoga · Marko", attempt.Parameters["ClassName"]);
    }

    // The venue-less branch resolves reachability directly off the subject's own actor id (no Client to
    // read a LinkedActorId off), so its own overload takes the actor id straight rather than through a Client.
    private static (BookingParticipantCancellationNotificationHandler Handler, List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, IReadOnlyDictionary<string, string> Parameters)> Attempted)
        BuildVenueless(PlatformActorId actorId, bool telegramBound, ScheduleSlot? slot)
    {
        var attempted = new List<(NotificationChannel, string, string, IReadOnlyDictionary<string, string>)>();

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(slot));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var req = ci.ArgAt<NotificationRequest>(0);
                attempted.Add((req.Channel, req.RecipientRef, req.TemplateKey, req.Parameters));
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var handler = new BookingParticipantCancellationNotificationHandler(
            request,
            Substitute.For<IClientRepository>(),
            HostReachability.For(actorId, telegramBound),
            slots,
            Substitute.For<IHallRepository>(),
            new StudioTime(new ConfigurationBuilder().Build()),
            RealLocalizer(),
            new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
            NullLogger<BookingParticipantCancellationNotificationHandler>.Instance);

        return (handler, attempted);
    }

    private static IStringLocalizer<SharedResource> RealLocalizer() =>
        new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance));

    private static Client ALinkedClient(TenantId tenantId, Guid clientId)
    {
        var client = Client.CreateLinked(tenantId, new PlatformActorId(clientId), $"{clientId}@example.test");
        client.ClearDomainEvents();
        return client;
    }

    private static OutboxMessage AClientCancellation(
        TenantId tenantId, Guid bookingId, Guid clientId, Guid slotId, string reasonCode) =>
        OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = tenantId.Value },
                BookingId = new { Value = bookingId },
                Subject = new { Kind = BookingSubjectKind.Client, Id = clientId },
                SlotId = new { Value = slotId },
                OccurredAtUtc = DateTimeOffset.UtcNow,
                ReasonCode = reasonCode,
            }),
            DateTimeOffset.UtcNow);

    private static OutboxMessage AVenuelessCancellation(
        Guid bookingId, Guid actorId, Guid slotId, string reasonCode) =>
        OutboxMessage.For(
            null,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new
            {
                TenantId = (object?)null,
                BookingId = new { Value = bookingId },
                Subject = new { Kind = BookingSubjectKind.PlatformActor, Id = actorId },
                SlotId = new { Value = slotId },
                OccurredAtUtc = DateTimeOffset.UtcNow,
                ReasonCode = reasonCode,
            }),
            DateTimeOffset.UtcNow);

    [Theory]
    [InlineData("client_request")]
    [InlineData("reschedule")]
    [InlineData("host_transfer")]
    [InlineData("payment_expired")]
    [InlineData("payment_failed")]
    [InlineData("payment_never_started")]
    [InlineData("walk_in_admission_failed")]
    [InlineData("merge_duplicate")]
    [InlineData("account_merge_duplicate")]
    public async Task HandleAsync_SelfOrLapseReasonCode_RequestsNothing(string reasonCode)
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), clientId, Guid.NewGuid(), reasonCode), CancellationToken.None);

        Assert.Empty(attempted);
    }

    // A studio's own typed reason, and the documented catch-all default (an unrecognised future code) must
    // notify — the failure mode of a wrong "yes" here is one extra email, and of a wrong "no" is a person
    // who never finds out their booking is gone.
    [Theory]
    [InlineData("studio_closed_class")]
    [InlineData("host_added_in_error")]
    [InlineData("some_future_reason_nobody_has_written_yet")]
    public async Task HandleAsync_StudioOrUnrecognisedReasonCode_Notifies(string reasonCode)
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), clientId, Guid.NewGuid(), reasonCode), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal($"client:{clientId}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(BookingParticipantCancellationNotificationHandler.TemplateKey, a.TemplateKey));
    }

    [Fact]
    public async Task HandleAsync_ClientHasNoLinkedActor_RequestsOnlyEmail()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var unlinkedClient = Client.Create(tenantId, "Test", "Client", $"{clientId}@example.test", gdprConsentGiven: true);
        var (handler, attempted) = Build(_ => true, unlinkedClient);

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), clientId, Guid.NewGuid(), "host_added_in_error"), CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal(NotificationChannel.Email, attempt.Channel);
    }

    [Fact]
    public async Task HandleAsync_TenantSlotWithHall_ParametersCarryClassNameWhenWhereAndTargetRoute()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var hall = Hall.Create(tenantId, "Studio Hall A", capacity: 20);
        var startUtc = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(
            tenantId, "Ranok Vinyasa", new TimeRange(startUtc, startUtc.AddHours(1)),
            capacity: 10, discipline: "yoga", hall.Id, instructorId: null);
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), slot: slot, hall: hall);

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), clientId, slot.Id.Value, "host_added_in_error"), CancellationToken.None);

        Assert.All(attempted, a => Assert.Equal("Ranok Vinyasa", a.Parameters["ClassName"]));
        Assert.All(attempted, a => Assert.Equal("Studio Hall A", a.Parameters["Where"]));
        Assert.All(attempted, a => Assert.Equal($"/me/event/{slot.Id.Value}", a.Parameters[NotificationParameterKeys.TargetRoute]));
    }

    // «Скасування» is «Термін» within 24 h of the class and «Інфо» later; a class that is not found has no start and is not pushed.
    [Theory]
    [InlineData(3, true)]
    [InlineData(72, false)]
    public async Task HandleAsync_StudentWithADevice_IsPushed_OnlyWhenTheClassIsWithin24Hours(int hours, bool pushed)
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var hall = Hall.Create(tenantId, "Studio Hall A", capacity: 20);
        var startUtc = TimeProvider.System.GetUtcNow().AddHours(hours);
        var slot = ScheduleSlot.Create(
            tenantId, "Ranok Vinyasa", new TimeRange(startUtc, startUtc.AddHours(1)), capacity: 10, discipline: "yoga", hall.Id, instructorId: null);
        var client = ALinkedClient(tenantId, clientId);
        var (handler, attempted) = Build(_ => true, client, slot: slot, hall: hall, device: true);

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), clientId, slot.Id.Value, "host_added_in_error"), CancellationToken.None);

        Assert.Equal(pushed ? 1 : 0, attempted.Count(a => a.Item1 == NotificationChannel.WebPush));
    }

    [Fact]
    public async Task HandleAsync_StudentWithADevice_AClassThatIsNotFound_IsNotPushed()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), slot: null, device: true);

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), clientId, Guid.NewGuid(), "host_added_in_error"), CancellationToken.None);

        Assert.DoesNotContain(attempted, a => a.Item1 == NotificationChannel.WebPush);
    }

    [Fact]
    public async Task HandleAsync_SlotNotFound_TargetsFeed_NoClassNameOrWhere()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), slot: null);

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), clientId, Guid.NewGuid(), "host_added_in_error"), CancellationToken.None);

        Assert.All(attempted, a => Assert.Equal("/me/feed", a.Parameters[NotificationParameterKeys.TargetRoute]));
        Assert.All(attempted, a => Assert.False(a.Parameters.ContainsKey("ClassName")));
        Assert.All(attempted, a => Assert.False(a.Parameters.ContainsKey("Where")));
    }

    // DEC-119/#6311 — the venue-less branch: the participant IS a platform actor directly, with no CRM
    // client to resolve through, and the slot has no tenant to look it up under either.
    [Fact]
    public async Task HandleAsync_VenuelessBooking_AddressesTheActorDirectly()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var startUtc = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(
            TenantId.New(), "Online Flow", new TimeRange(startUtc, startUtc.AddHours(1)),
            capacity: 10, discipline: "yoga", hallId: null, instructorId: null);
        var (handler, attempted) = BuildVenueless(actorId, telegramBound: true, slot: slot);

        await handler.HandleAsync(
            AVenuelessCancellation(Guid.NewGuid(), actorId.Value, slot.Id.Value, "slot_owner_cancelled"),
            CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal($"/me/event/{slot.Id.Value}", a.Parameters[NotificationParameterKeys.TargetRoute]));
        // Rendered with no recipient culture known, so this resolves to the product default (Ukrainian).
        Assert.All(attempted, a => Assert.Equal("онлайн", a.Parameters["Where"]));
    }

    [Fact]
    public async Task HandleAsync_VenuelessBooking_SelfOrLapseReasonCode_RequestsNothing()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var (handler, attempted) = BuildVenueless(actorId, telegramBound: true, slot: null);

        await handler.HandleAsync(
            AVenuelessCancellation(Guid.NewGuid(), actorId.Value, Guid.NewGuid(), "client_request"),
            CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task HandleAsync_DuplicateOnOneChannel_StillAttemptsTheOther()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(channel => channel != NotificationChannel.Email, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(
            AClientCancellation(tenantId, Guid.NewGuid(), clientId, Guid.NewGuid(), "host_added_in_error"), CancellationToken.None);

        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Telegram);
    }

    [Fact]
    public async Task HandleAsync_UnreadablePayload_ThrowsRatherThanSwallow()
    {
        var (handler, _) = Build(_ => true, client: null);
        var message = OutboxMessage.For(
            TenantId.New(), "FlowOS.Modules.Booking.Domain.Events.BookingCancelled", "{}", DateTimeOffset.UtcNow);

        await Assert.ThrowsAnyAsync<Exception>(
            () => handler.HandleAsync(message, CancellationToken.None));
    }

    [Fact]
    public void TemplateKey_IsRegisteredInTheTaxonomy()
    {
        Assert.True(FlowOS.Modules.Notifications.Domain.Taxonomy.NotificationTaxonomy.IsRegistered(
            BookingParticipantCancellationNotificationHandler.TemplateKey));
    }
}
