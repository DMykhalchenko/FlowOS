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
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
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
    private static (BookingConfirmedNotificationHandler Handler, List<(NotificationChannel Channel, string RecipientRef)> Attempted)
        Build(Func<NotificationChannel, bool> tryAddSucceeds, Client? client, bool telegramBound = true)
    {
        var attempted = new List<(NotificationChannel, string)>();

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(client));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                attempted.Add((request.Channel, request.RecipientRef));
                return Task.FromResult(tryAddSucceeds(request.Channel));
            });

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>());

        var handler = new BookingConfirmedNotificationHandler(
            request,
            clients,
            HostReachability.For(client?.LinkedActorId, telegramBound),
            NullLogger<BookingConfirmedNotificationHandler>.Instance);

        return (handler, attempted);
    }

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

    [Fact]
    public async Task HandleAsync_UnreadablePayload_ThrowsRatherThanSwallow()
    {
        var (handler, _) = Build(_ => true, client: null);
        var message = OutboxMessage.For(
            TenantId.New(), "FlowOS.Modules.Booking.Domain.Events.BookingCreated", "{}", DateTimeOffset.UtcNow);

        // "{}" deserializes to a payload with all-null required properties, which the record's non-nullable
        // GuidValue fields cannot hold — a genuine bug (bad event shape), not a domain rejection, so it must
        // bubble rather than being logged and swallowed like a DuplicateRequest.
        await Assert.ThrowsAnyAsync<Exception>(
            () => handler.HandleAsync(message, CancellationToken.None));
    }
}
