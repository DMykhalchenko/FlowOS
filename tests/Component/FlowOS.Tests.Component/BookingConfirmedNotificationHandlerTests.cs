using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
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

namespace FlowOS.Tests.Component;

// #3671 — a booking-confirmed receipt used to be requested on Telegram ONLY. A studio with no Telegram bot
// configured left the client with zero working channels for their own booking receipt and no way to find
// out. Email needs no binding precondition, so it is now requested unconditionally alongside Telegram —
// these tests prove both channels are actually asked for, and that one channel's domain rejection cannot
// prevent the other from being requested.
//
// #4494 — Telegram is also gated on the client actually being reachable on it: a client is not necessarily
// a linked platform actor at all, and an unlinked client (or a linked one with no deliverable binding)
// previously got a Telegram row that could only ever fail. Default is DELIBERATELY a linked, telegramBound
// client — every test above this comment was written before the gate existed and asserts both channels
// are requested; leaving the default unreachable would have quietly turned each into a test of the
// unreachable path while keeping its old name (same reasoning as HostReachability.For's own default).
public sealed class BookingConfirmedNotificationHandlerTests
{
    private static (BookingConfirmedNotificationHandler Handler, List<(NotificationChannel Channel, string RecipientRef, IReadOnlyDictionary<string, string> Parameters)> Attempted)
        Build(Func<NotificationChannel, bool> tryAddSucceeds, Client? client, bool telegramBound = true, ScheduleSlot? slot = null, Hall? hall = null, Tenant? tenant = null)
    {
        var attempted = new List<(NotificationChannel, string, IReadOnlyDictionary<string, string>)>();

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(client));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(slot));

        var halls = Substitute.For<IHallRepository>();
        halls.FindAsync(Arg.Any<HallId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(hall));

        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(tenant));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                attempted.Add((request.Channel, request.RecipientRef, request.Parameters));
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

        var handler = new BookingConfirmedNotificationHandler(
            request,
            clients,
            HostReachability.For(client?.LinkedActorId, telegramBound),
            slots,
            new ClassWhereLine(halls, tenants, RealLocalizer()),
            new StudioTime(new ConfigurationBuilder().Build()),
            RealLocalizer(),
            NullLogger<BookingConfirmedNotificationHandler>.Instance);

        return (handler, attempted);
    }

    private static IStringLocalizer<SharedResource> RealLocalizer() =>
        new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance));

    private static Client ALinkedClient(TenantId tenantId, Guid clientId)
    {
        var client = Client.CreateLinked(tenantId, new PlatformActorId(clientId), $"{clientId}@example.test");
        client.ClearDomainEvents();
        return client;
    }

    private static OutboxMessage ABookingCreatedMessage(TenantId tenantId, Guid bookingId, Guid clientId) =>
        OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Booking.Domain.Events.BookingCreated",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = tenantId.Value },
                BookingId = new { Value = bookingId },
                ClientId = new { Value = clientId },
                SlotId = new { Value = Guid.NewGuid() },
                OccurredAtUtc = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task HandleAsync_RequestsBothEmailAndTelegram_ForTheSameRecipientAndCorrelation()
    {
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Email && a.RecipientRef == $"client:{clientId}");
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Telegram && a.RecipientRef == $"client:{clientId}");
    }

    [Fact]
    public async Task HandleAsync_WhenTelegramWasAlreadyRequested_StillRequestsEmail()
    {
        // A replay after a crash between the two requests: Telegram's row already exists from the first
        // attempt (TryAddAsync refuses it as a duplicate), Email's does not yet. Email must still go out —
        // one channel's replay must not swallow the other's first-ever request.
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(channel => channel != NotificationChannel.Telegram, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Email);
    }

    [Fact]
    public async Task HandleAsync_WhenEmailWasAlreadyRequested_StillRequestsTelegram()
    {
        // The mirror of the case above — Email's row already exists, Telegram's does not yet.
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(channel => channel != NotificationChannel.Email, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Telegram);
    }

    [Fact]
    public async Task HandleAsync_DoesNotThrow_WhenBothChannelsWereAlreadyRequested()
    {
        // A full replay of an already-fully-handled event: both rows exist. Both attempts hit
        // DuplicateRequest and both must be swallowed — this is the exactly-once-effect case ADR-0015
        // relies on for at-least-once delivery.
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => false, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
    }

    [Fact]
    public async Task HandleAsync_ClientHasNoLinkedActor_RequestsOnlyEmail()
    {
        // #4494 — a tenant-local client who has never registered/logged in has no PlatformActorId to look
        // a Telegram binding up by. Requesting Telegram anyway is what produced 18 of 18 guaranteed-failure
        // rows on staging.
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var unlinkedClient = Client.Create(tenantId, "Test", "Client", $"{clientId}@example.test", gdprConsentGiven: true);
        var (handler, attempted) = Build(_ => true, unlinkedClient);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal(NotificationChannel.Email, attempt.Channel);
    }

    [Fact]
    public async Task HandleAsync_ClientLinkedButNoDeliverableTelegramBinding_RequestsOnlyEmail()
    {
        // The mirror case: a linked actor who simply never connected the Telegram bot. Same failure shape
        // as the unlinked case above, different cause — both must resolve to Email only.
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), telegramBound: false);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal(NotificationChannel.Email, attempt.Channel);
    }

    // #11914 — a client who booked with a phone alone has no address: an Email row for them can only fail at
    // dispatch and then reads in their bell as «Немає адреси для Email». No address, no e-mail attempt.
    private static Client APhoneOnlyLinkedClient(TenantId tenantId, Guid clientId)
    {
        var client = Client.CreateLinked(tenantId, new PlatformActorId(clientId), email: null, phone: "+380671234567");
        client.ClearDomainEvents();
        return client;
    }

    [Fact]
    public async Task HandleAsync_ClientWithoutAnAddress_RequestsNoEmail_ButStillTelegramWhenBound()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, APhoneOnlyLinkedClient(tenantId, clientId), telegramBound: true);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, Guid.NewGuid(), clientId), CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal(NotificationChannel.Telegram, attempt.Channel);
    }

    [Fact]
    public async Task HandleAsync_ClientWithoutAnAddressOrTelegram_RequestsNothing()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, APhoneOnlyLinkedClient(tenantId, clientId), telegramBound: false);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, Guid.NewGuid(), clientId), CancellationToken.None);

        Assert.Empty(attempted);
    }

    // #5599 — event identity, the delivery address, and a deep link, so the receipt is no longer a dead
    // end (AGENTS.md → notification-pipeline-blueprint.md → Required Content Contract).
    [Fact]
    public async Task HandleAsync_SlotHasAHall_ParametersCarryClassNameWhenWhereAndTargetRoute()
    {
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var hall = Hall.Create(tenantId, "Studio Hall A", capacity: 20);
        var startUtc = DateTimeOffset.UtcNow.AddDays(1);
        var slot = ScheduleSlot.Create(
            tenantId, "Ranok Vinyasa",
            new TimeRange(startUtc, startUtc.AddHours(1)),
            capacity: 10, discipline: "yoga", hall.Id, instructorId: null);
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), slot: slot, hall: hall);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        // #5599 — the studio's own local time, not the raw UTC instant (StudioTime.ToDisplay is the fix
        // #3058/#945 already put in place for this exact class of bug). Computed via the SAME StudioTime
        // the handler uses, rather than hard-coding a UTC offset the DST calendar would eventually break.
        var expectedWhen = new StudioTime(new ConfigurationBuilder().Build())
            .ToDisplay(startUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of());
        Assert.All(attempted, a => Assert.Equal("Ranok Vinyasa", a.Parameters["ClassName"]));
        Assert.All(attempted, a => Assert.Equal("Studio Hall A", a.Parameters["Where"]));
        // #5729 — the destination is the booked event's own page, not the feed: the slot is already
        // resolved above for ClassName/When/Where, so no further id resolution is needed to link to it.
        Assert.All(attempted, a => Assert.Equal($"/me/event/{slot.Id.Value}", a.Parameters[NotificationParameterKeys.TargetRoute]));
        Assert.All(attempted, a => Assert.Equal(expectedWhen, a.Parameters["When"]));
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Email && a.Parameters["DeliveredTo"] == $"{clientId}@example.test");
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Telegram && a.Parameters["DeliveredTo"] == "Telegram");
    }

    // D52-P8 (owner 09.11 22:09): an in-person class says «Де» as hall · the space's address · its «Уточнення»; one text for every channel.
    [Fact]
    public async Task HandleAsync_InPersonClass_WhereIsHallThenAddressThenClarification()
    {
        var tenantId = TenantId.New();
        var hall = Hall.Create(tenantId, "Зал 1", capacity: 20);
        // #10330 — relative to now: ScheduleSlot.Create refuses a start in the past, so a fixed date fails the day it passes.
        var slotStart = TimeProvider.System.GetUtcNow().AddDays(1);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), capacity: 10, discipline: "yoga", hall.Id, instructorId: null);
        var tenant = Tenant.Create(tenantId, "Простір", "prostir");
        tenant.ChangeAddress("owner", "вул. Сагайдачного, 12", "Київ", "2 поверх", null, slotStart);
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), slot: slot, hall: hall, tenant: tenant);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, Guid.NewGuid(), clientId), CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal("Зал 1 · вул. Сагайдачного, 12, Київ · 2 поверх", a.Parameters["Where"]));
    }

    // A part that is empty is not added: no clarification, no « · » dangling.
    [Fact]
    public async Task HandleAsync_InPersonClass_WithoutAClarification_AddsNothingAfterTheAddress()
    {
        var tenantId = TenantId.New();
        var hall = Hall.Create(tenantId, "Зал 1", capacity: 20);
        // #10330 — relative to now: ScheduleSlot.Create refuses a start in the past, so a fixed date fails the day it passes.
        var slotStart = TimeProvider.System.GetUtcNow().AddDays(1);
        var slot = ScheduleSlot.Create(tenantId, "Yoga", new TimeRange(slotStart, slotStart.AddHours(1)), capacity: 10, discipline: "yoga", hall.Id, instructorId: null);
        var tenant = Tenant.Create(tenantId, "Простір", "prostir");
        tenant.ChangeAddress("owner", "вул. Сагайдачного, 12", "Київ", null, null, slotStart);
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), slot: slot, hall: hall, tenant: tenant);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, Guid.NewGuid(), clientId), CancellationToken.None);

        Assert.All(attempted, a => Assert.Equal("Зал 1 · вул. Сагайдачного, 12, Київ", a.Parameters["Where"]));
    }

    [Fact]
    public async Task HandleAsync_VenuelessSlot_WhereIsOnline()
    {
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var slot = ScheduleSlot.Create(
            tenantId, "Online Flow",
            new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)),
            capacity: 10, discipline: "yoga", hallId: null, instructorId: null);
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), slot: slot);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        // Rendered via NotificationCulture.Render() with no recipient culture known, so this resolves to
        // the product default (Ukrainian, #2909) — "Online" in English is the wrong expectation, not "Where".
        Assert.All(attempted, a => Assert.Equal("онлайн", a.Parameters["Where"]));
    }

    [Fact]
    public async Task HandleAsync_SlotNotFound_StillCarriesTargetRoute_NoClassNameOrWhere()
    {
        // A slot deleted since the booking, or an event racing ahead of the read model: there is no event
        // page left to link to, so the destination degrades to the feed alongside the rest of the
        // enrichment (#5729 — the destination is /me/event/{slotId} exactly when the slot resolves).
        var tenantId = TenantId.New();
        var bookingId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId), slot: null);

        await handler.HandleAsync(ABookingCreatedMessage(tenantId, bookingId, clientId), CancellationToken.None);

        Assert.All(attempted, a => Assert.Equal("/me/feed", a.Parameters[NotificationParameterKeys.TargetRoute]));
        Assert.All(attempted, a => Assert.False(a.Parameters.ContainsKey("ClassName")));
        Assert.All(attempted, a => Assert.False(a.Parameters.ContainsKey("Where")));
    }

    [Fact]
    public async Task HandleAsync_VenuelessBooking_RequestsNothing_AndDoesNotThrow()
    {
        var (handler, attempted) = Build(_ => true, client: null);

        await handler.HandleAsync(AVenuelessBookingCreatedMessage(), CancellationToken.None);

        Assert.Empty(attempted);
    }

    // #7328 / DEC-211 — the REAL events, serialized by the aggregate that raises them, so the test proves the wire shape the
    // handler reads ("Source":"WalkIn") and not what its author assumed it to be.
    private static OutboxMessage ARealBookingCreatedMessage(TenantId tenantId, Guid clientId, bool walkIn)
    {
        var slot = new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(Guid.NewGuid());
        var booking = walkIn
            ? FlowOS.Modules.Booking.Domain.Entities.Booking.CreateForWalkIn(
                tenantId, new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(clientId), slot, tenantSuspended: false,
                bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow)
            : FlowOS.Modules.Booking.Domain.Entities.Booking.Create(
                tenantId, new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(clientId), slot, tenantSuspended: false,
                bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow);

        var created = Assert.Single(booking.DomainEvents.OfType<FlowOS.Modules.Booking.Domain.Events.BookingCreated>());
        return OutboxMessage.For(tenantId, "FlowOS.Modules.Booking.Domain.Events.BookingCreated", JsonSerializer.Serialize(created), DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task HandleAsync_WalkInBooking_RequestsNothing_BecauseThePersonIsStandingAtTheDesk()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(ARealBookingCreatedMessage(tenantId, clientId, walkIn: true), CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task HandleAsync_SelfServiceBooking_StillNotifies_SoTheWalkInSuppressionIsNotAGlobalOff()
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true, ALinkedClient(tenantId, clientId));

        await handler.HandleAsync(ARealBookingCreatedMessage(tenantId, clientId, walkIn: false), CancellationToken.None);

        Assert.NotEmpty(attempted);
    }

    // #6554 / DEC-119 — the REAL event, serialized, for a venue-less booking: TenantId and ClientId come out
    // as JSON null (an anonymous object with nulls would prove only what the test author assumed).
    private static OutboxMessage AVenuelessBookingCreatedMessage() =>
        OutboxMessage.For(
            tenantId: null,
            "FlowOS.Modules.Booking.Domain.Events.BookingCreated",
            JsonSerializer.Serialize(new FlowOS.Modules.Booking.Domain.Events.BookingCreated(
                TenantIdOrNull: null,
                new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(Guid.NewGuid()),
                FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(PlatformActorId.New()),
                new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(Guid.NewGuid()),
                DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task HandleAsync_UnreadablePayload_ThrowsRatherThanSwallow()
    {
        var (handler, _) = Build(_ => true, client: null);
        var message = OutboxMessage.For(
            TenantId.New(), "FlowOS.Modules.Booking.Domain.Events.BookingCreated",
            JsonSerializer.Serialize(new { TenantId = new { Value = Guid.NewGuid() }, ClientId = new { Value = Guid.NewGuid() } }),
            DateTimeOffset.UtcNow);

        // A payload naming a tenant and client but no booking/slot deserializes to a record whose required
        // GuidValue fields are null — a genuine bug (bad event shape), not a domain rejection, so it must
        // bubble rather than being logged and swallowed like a DuplicateRequest. (Both ids null is NOT this
        // case: that is a venue-less booking and is skipped on purpose, #6554.)
        await Assert.ThrowsAnyAsync<Exception>(
            () => handler.HandleAsync(message, CancellationToken.None));
    }
}
