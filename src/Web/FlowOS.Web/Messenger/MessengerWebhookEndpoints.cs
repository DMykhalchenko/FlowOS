// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Messenger;

// #3858 — does not exist for Messenger before this issue, unlike Telegram's per-tenant bot webhook.
// Meta allows exactly one webhook URL per App (shared across every Page/IG account, DEC-064), so this
// is a single global route, not one per tenant — tenant is resolved per-entry downstream
// (IMessengerPageConnectionRepository.FindByPageIdAcrossTenantsAsync), not from the route.
internal static class MessengerWebhookEndpoints
{
    private const string Route = "/messenger/webhook";

    internal static IEndpointRouteBuilder MapMessengerWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        // The one-time GET handshake Meta performs when the webhook subscription is configured in the
        // App dashboard — proves whoever configured the subscription knew FlowOS's own verify token.
        // Distinct from DEC-065's HMAC check below, which verifies every subsequent POST delivery.
        app.MapGet(Route, (
            HttpRequest request,
            IOptions<MetaAppOptions> options,
            ILogger<MessengerWebhookEndpointsMarker> logger) =>
        {
            var mode = request.Query["hub.mode"].FirstOrDefault();
            var token = request.Query["hub.verify_token"].FirstOrDefault();
            var challenge = request.Query["hub.challenge"].FirstOrDefault();

            // #5375 — an UNSET secret must refuse, not match. MetaAppOptions defaults WebhookVerifyToken
            // to string.Empty, and ConstantTimeEquals rejects only null — so `ConstantTimeEquals("", "")`
            // is TRUE, and a caller sending an empty hub.verify_token completed the handshake and got the
            // challenge echoed back. Measured on staging before this fix: empty token → 200 + the
            // challenge, wrong token → 403. "Not configured" and "configured to empty" are different
            // states and this guard was treating them as one.
            //
            // Logged at Warning because reaching it means the Meta integration is not configured at all:
            // Meta echoes back the token whoever set up the subscription typed, so an empty one also
            // fails every LEGITIMATE handshake. Silence here would leave both halves invisible.
            if (string.IsNullOrEmpty(options.Value.WebhookVerifyToken))
            {
                logger.LogWarning(
                    "Messenger webhook handshake refused: Meta:WebhookVerifyToken is not configured, so no handshake can succeed.");
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            if (mode != "subscribe" || challenge is null
                || !ConstantTimeEquals(token, options.Value.WebhookVerifyToken))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            return Results.Text(challenge, "text/plain");
        });

        app.MapPost(Route, async (
            HttpRequest request,
            IOptions<MetaAppOptions> options,
            IMessengerWebhookProcessor processor,
            ILogger<MessengerWebhookEndpointsMarker> logger,
            CancellationToken ct) =>
        {
            using var reader = new StreamReader(request.Body);
            var rawJson = await reader.ReadToEndAsync(ct);

            // DEC-065 — read the raw body BEFORE any parsing, verify HMAC-SHA256(body, appSecret)
            // against X-Hub-Signature-256 before touching the payload at all.
            var signatureHeader = request.Headers["X-Hub-Signature-256"].FirstOrDefault();
            if (!VerifySignature(rawJson, signatureHeader, options.Value.AppSecret))
            {
                logger.LogWarning("Messenger webhook signature mismatch — request rejected.");
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            logger.LogInformation("Messenger webhook: a signed delivery of {Length} chars was accepted.", rawJson.Length);

            await processor.ProcessAsync(rawJson, ct);

            // Meta requires 200 within 20s regardless of downstream outcome, or it will retry —
            // same discipline as TelegramWebhookEndpoints.
            return Results.Ok();
        });

        return app;
    }

    internal static bool VerifySignature(string rawBody, string? signatureHeader, string? appSecret)
    {
        // An unconfigured secret cannot verify anything — same fail-CLOSED discipline as
        // MetaSignedRequest.Verify (#3855): computing HMAC-SHA256 with an empty/null key still produces
        // a real hash, so skipping this check would make a misconfigured deployment accept ANY payload
        // whose signature was computed the same way, silently turning "unconfigured" into "everyone is
        // authorised" instead of an honest refusal.
        if (string.IsNullOrWhiteSpace(appSecret))
            return false;

        const string prefix = "sha256=";
        if (signatureHeader is null || !signatureHeader.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        var providedHex = signatureHeader[prefix.Length..];
        var computed = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), Encoding.UTF8.GetBytes(rawBody));
        var computedHex = Convert.ToHexStringLower(computed);

        return ConstantTimeEquals(providedHex, computedHex);
    }

    private static bool ConstantTimeEquals(string? a, string? b)
    {
        if (a is null || b is null) return false;
        var aBytes = Encoding.UTF8.GetBytes(a);
        var bBytes = Encoding.UTF8.GetBytes(b);
        return aBytes.Length == bBytes.Length && CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
    }

    private sealed class MessengerWebhookEndpointsMarker;
}
