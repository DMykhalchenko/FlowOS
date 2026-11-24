// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.LiveSignals;

// D52-X32 — a notification was requested for a person, and it has a sound (EventSoundCatalog): tell the screens they have open to play it. A signal carries no data (ADR-0026), so the KIND is the sound — one kind
// per sound — and the screen decides whether it plays (quiet hours, not on that event's screen, not within 10 s of another). «Повідомлення» is not here: a message is no notification request, its sound follows the
// ConversationMessage signal.
//
// Best-effort like InboxChangedOnNotificationRequestedHandler, for the same reason: it is one subscriber of an outbox message, and an exception here would mark the message failed for the subscriber that delivers
// the notification. Idempotent: delivery is at-least-once and the event is raised once per channel, so one matter can signal twice — the screen's 10-second gap makes that one sound.
internal sealed class EventSoundOnNotificationRequestedHandler(
    ILiveSignals signals,
    IPersonalDataSubjectResolver subjects,
    ILogger<EventSoundOnNotificationRequestedHandler> logger) : IOutboxEventHandler
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    public string EventType => typeof(NotificationRequested).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(message.Payload, Json);
            if (payload?.TemplateKey is not { } templateKey || payload.Channel is not { } channel || !RecipientRef.TryParse(payload.RecipientRef, out var recipient))
                return;

            if (EventSoundCatalog.SoundOf(templateKey, channel) is not { } sound)
                return;

            var actor = await RecipientActors.ResolveAsync(subjects, recipient, message.TenantId, cancellationToken).ConfigureAwait(false);
            if (actor is not { } person)
                return;

            await signals.PublishAsync(
                LiveSignalScope.ForActor(person),
                new LiveSignal(KindOf(sound), message.Id),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Event-sound signal for notification message {MessageId} could not be published; the person simply hears nothing", message.Id);
        }
    }

    public static LiveSignalKind KindOf(EventSound sound) => sound switch
    {
        EventSound.Payment => LiveSignalKind.SoundPayment,
        EventSound.Booking => LiveSignalKind.SoundBooking,
        EventSound.Attention => LiveSignalKind.SoundAttention,
        _ => throw new ArgumentOutOfRangeException(nameof(sound), sound, "this sound has no signal kind of its own"),
    };

    private sealed record Payload(string? TemplateKey, NotificationChannel? Channel, string? RecipientRef);
}
