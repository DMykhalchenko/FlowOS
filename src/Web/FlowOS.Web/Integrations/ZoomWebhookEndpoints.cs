// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Zoom;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Integrations;

// Z3 (#10375, DEC-411) — the one URL Zoom calls: /webhooks/zoom, the path zoom-integrations-setup.md reserves for the Event Subscription. Anonymous on purpose (Zoom cannot sign in) and so safe only because
// EVERY request that is not the validation challenge is verified against the app's Secret Token before a byte of it is read. Behind Release.Integrations.Zoom, like the rest.
//
// What it does: answers Zoom's endpoint validation (HMAC of the plain token, within Zoom's 3 seconds); stores meeting.participant_joined / meeting.participant_left of meetings FlowOS made, once each; answers 200
// to every other authentic event so Zoom does not retry it. What it never does: keep a name, an e-mail or a phone number — Zoom sends them, they are not read.
internal static class ZoomWebhookEndpoints
{
    private const int MaxBodyBytes = 256 * 1024;
    private const string JoinedEvent = "meeting.participant_joined";
    private const string LeftEvent = "meeting.participant_left";
    private const string ValidationEvent = "endpoint.url_validation";

    internal static IEndpointRouteBuilder MapZoomWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/webhooks/zoom", HandleAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> HandleAsync(
        HttpRequest request, IZoomClient zoom, IOptions<ZoomOptions> options, ReceiveZoomParticipantEventHandler handler, TimeProvider time,
        ILogger<ZoomWebhookEndpointsMarker> logger, CancellationToken cancellationToken)
    {
        if (!zoom.IsEnabled)
            return Results.NotFound();

        var secret = options.Value.WebhookSecretToken;
        if (string.IsNullOrWhiteSpace(secret))
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        if (request.ContentLength is > MaxBodyBytes)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        string rawBody;
        using (var reader = new StreamReader(request.Body))
            rawBody = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        if (rawBody.Length > MaxBodyBytes)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return Results.BadRequest();
        }

        using (document)
        {
            var root = document.RootElement;
            var eventName = Str(root, "event");

            // Zoom's validation challenge: answered with the hash of the plain token, keyed by the Secret Token.
            if (eventName == ValidationEvent)
            {
                var plainToken = root.TryGetProperty("payload", out var p) ? Str(p, "plainToken") : null;
                if (string.IsNullOrEmpty(plainToken))
                    return Results.BadRequest();

                return Results.Json(new { plainToken, encryptedToken = ZoomWebhookVerifier.EncryptChallenge(secret, plainToken) });
            }

            var now = time.GetUtcNow();
            if (!ZoomWebhookVerifier.IsAuthentic(secret, request.Headers["x-zm-request-timestamp"].FirstOrDefault(), request.Headers["x-zm-signature"].FirstOrDefault(), rawBody, now))
            {
                logger.LogWarning("A Zoom webhook delivery failed signature verification");
                return Results.Unauthorized();
            }

            if (eventName is not (JoinedEvent or LeftEvent) || !TryParseParticipantEvent(root, eventName == JoinedEvent, now, out var command))
                return Results.Ok();

            var outcome = await handler.HandleAsync(command, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Zoom {Kind} event for meeting {MeetingId}: {Outcome}", command.Kind, command.MeetingId, outcome);
            return Results.Ok();
        }
    }

    // Only what Zoom's reference lists for these two events (read 2026-11-14): payload.object.id / uuid, payload.object.participant.{participant_uuid, registrant_id, join_time | leave_time}. The name, e-mail, phone
    // number and the per-meeting user id are never read.
    internal static bool TryParseParticipantEvent(JsonElement root, bool joined, DateTimeOffset now, out ReceiveZoomParticipantEventCommand command)
    {
        command = default!;
        if (!root.TryGetProperty("payload", out var payload) || !payload.TryGetProperty("object", out var meeting))
            return false;

        if (!long.TryParse(Str(meeting, "id"), out var meetingId) || meetingId <= 0)
            return false;

        if (!meeting.TryGetProperty("participant", out var participant))
            return false;

        var timeText = Str(participant, joined ? "join_time" : "leave_time");
        DateTimeOffset occurredAt;
        if (!string.IsNullOrEmpty(timeText) && DateTimeOffset.TryParse(timeText, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
            occurredAt = parsed.ToUniversalTime();
        else if (root.TryGetProperty("event_ts", out var ts) && ts.TryGetInt64(out var millis))
            occurredAt = DateTimeOffset.FromUnixTimeMilliseconds(millis);
        else
            return false;

        command = new ReceiveZoomParticipantEventCommand(
            joined ? ZoomParticipantEventKind.Joined : ZoomParticipantEventKind.Left,
            meetingId,
            Str(meeting, "uuid") ?? string.Empty,
            Str(participant, "participant_uuid") ?? string.Empty,
            Str(participant, "registrant_id"),
            occurredAt,
            now);
        return true;
    }

    // A JSON value read as text whether Zoom sent it as a string or a number.
    private static string? Str(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null,
            }
            : null;

    private sealed class ZoomWebhookEndpointsMarker;
}
