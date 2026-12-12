using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #5640 — WaitlistPromotedNotificationHandler predates StudioTime (#3058/#945) and formatted
// PromotionExpiresAtUtc directly, so a deadline stored e.g. 17:00Z showed as 17:00 instead of the
// actual 19:00/20:00 Kyiv local time. This mirrors the equivalent regression test #5599 added for
// BookingConfirmedNotificationHandler's own "When" parameter.
public sealed class WaitlistPromotedNotificationHandlerTests
{
    private static (WaitlistPromotedNotificationHandler Handler, List<(NotificationChannel Channel, string RecipientRef, IReadOnlyDictionary<string, string> Parameters)> Attempted)
        Build(Func<NotificationChannel, bool> tryAddSucceeds)
    {
        var attempted = new List<(NotificationChannel, string, IReadOnlyDictionary<string, string>)>();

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

        var handler = new WaitlistPromotedNotificationHandler(
            request,
            new StudioTime(new ConfigurationBuilder().Build()),
            Substitute.For<IScheduleSlotRepository>(),
            Substitute.For<ITenantRepository>(),
            NullLogger<WaitlistPromotedNotificationHandler>.Instance);

        return (handler, attempted);
    }

    private static OutboxMessage AWaitlistPromotedMessage(
        TenantId tenantId, Guid entryId, Guid clientId, DateTimeOffset promotionExpiresAtUtc, Guid? slotId = null, int subjectKind = 0) =>
        OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Booking.Domain.Events.WaitlistPromoted",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = tenantId.Value },
                EntryId = new { Value = entryId },
                ClientId = new { Value = clientId },
                SlotId = new { Value = slotId ?? Guid.NewGuid() },
                OccurredAtUtc = DateTimeOffset.UtcNow,
                PromotionExpiresAtUtc = promotionExpiresAtUtc,
                SubjectKind = subjectKind,
            }),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task HandleAsync_DeadlineAtIsStudioLocalTime_NotRawUtc()
    {
        var tenantId = TenantId.New();
        var entryId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        // Summer Kyiv (+3): a UTC instant whose local rendering must differ from its raw UTC string.
        var expiresAtUtc = new DateTimeOffset(2026, 7, 17, 17, 0, 0, TimeSpan.Zero);
        var (handler, attempted) = Build(_ => true);

        await handler.HandleAsync(
            AWaitlistPromotedMessage(tenantId, entryId, clientId, expiresAtUtc), CancellationToken.None);

        var expectedDeadline = new StudioTime(new ConfigurationBuilder().Build())
            .ToDisplay(expiresAtUtc).ToString("d MMMM, HH:mm", NotificationCulture.Of());
        var attempt = Assert.Single(attempted);
        Assert.Equal(expectedDeadline, attempt.Parameters["DeadlineAt"]);
        Assert.NotEqual(expiresAtUtc.ToString("d MMMM, HH:mm", NotificationCulture.Of()), attempt.Parameters["DeadlineAt"]);
    }

    // #6345 — the card opens the class whose seat freed up, where the booking is made. Before, nothing was
    // stored and the "waitlist" catch-all sent the person to the feed to go looking for it.
    [Fact]
    public async Task HandleAsync_StoresTheEventTheSeatFreedUpIn_AsTheCardsDestination()
    {
        var slotId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true);

        await handler.HandleAsync(
            AWaitlistPromotedMessage(TenantId.New(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddHours(2), slotId),
            CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal($"/me/event/{slotId}", attempt.Parameters[NotificationParameterKeys.TargetRoute]);
        Assert.Equal(
            $"/me/event/{slotId}",
            NotificationTarget.Resolve("telegram.waitlist.promoted", attempt.Parameters[NotificationParameterKeys.TargetRoute]));
    }

    [Fact]
    public async Task HandleAsync_RequestsTelegram_ForTheWaitlistedClient()
    {
        var tenantId = TenantId.New();
        var entryId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true);

        await handler.HandleAsync(
            AWaitlistPromotedMessage(tenantId, entryId, clientId, DateTimeOffset.UtcNow.AddHours(2)),
            CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal(NotificationChannel.Telegram, attempt.Channel);
        Assert.Equal($"client:{clientId}", attempt.RecipientRef);
    }

    // DEC-282 (#8781) — the seat offered to a practitioner's student goes to the PERSON ("actor:"), not to a CRM client they do not have.
    [Fact]
    public async Task HandleAsync_RequestsTelegram_ForTheWaitlistedActor_NotAClient()
    {
        var actorId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => true);

        await handler.HandleAsync(
            AWaitlistPromotedMessage(TenantId.New(), Guid.NewGuid(), actorId, new DateTimeOffset(2030, 1, 5, 11, 0, 0, TimeSpan.Zero), subjectKind: 1),
            CancellationToken.None);

        Assert.Equal($"actor:{actorId}", Assert.Single(attempted).RecipientRef);
    }

    [Fact]
    public async Task HandleAsync_DoesNotThrow_WhenAlreadyRequested()
    {
        // At-least-once replay of an already-fully-handled event: TryAddAsync refuses as a duplicate,
        // and that must be swallowed rather than retried forever.
        var tenantId = TenantId.New();
        var entryId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var (handler, attempted) = Build(_ => false);

        await handler.HandleAsync(
            AWaitlistPromotedMessage(tenantId, entryId, clientId, DateTimeOffset.UtcNow.AddHours(2)),
            CancellationToken.None);

        Assert.Single(attempted);
    }

    [Fact]
    public async Task HandleAsync_UnreadablePayload_ThrowsRatherThanSwallow()
    {
        var (handler, _) = Build(_ => true);
        var message = OutboxMessage.For(
            TenantId.New(), "FlowOS.Modules.Booking.Domain.Events.WaitlistPromoted", "{}", DateTimeOffset.UtcNow);

        await Assert.ThrowsAnyAsync<Exception>(
            () => handler.HandleAsync(message, CancellationToken.None));
    }
}
