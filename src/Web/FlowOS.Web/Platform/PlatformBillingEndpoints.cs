// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Platform;

internal static class PlatformBillingEndpoints
{
    internal static IEndpointRouteBuilder MapPlatformBillingEndpoints(this IEndpointRouteBuilder app)
    {
        // The authoritative async result path for platform billing (#3180d). Server-to-server webhook:
        // the acquirer POSTs with no session and no antiforgery token — the
        // signature IS the authentication, verified inside the handler BEFORE any state mutation, so
        // antiforgery (a CSRF defence for cookie-authed browser forms) would only make the endpoint
        // unreachable (app.UseAntiforgery() would route the tokenless POST to the SPA shell instead of the
        // handler). Mirrors /payments/callback. Thin by design: all parsing, verification, correlation and
        // idempotency live in ReconcileBillingWebhookHandler.
        app.MapPost("/platform/billing/callback", async (
            HttpRequest httpRequest,
            ReconcileBillingWebhookHandler handler,
            ILogger<PlatformBillingEndpointsMarker> logger,
            CancellationToken ct) =>
        {
            // #3971 — mirrors the LiqPay origin line on /payments/callback (#3967): first statement in
            // the body, so a payload that fails signature verification still leaves its origin on the
            // record. Origin metadata only: the payload and the signature are never logged.
            var origin = CallbackOrigin.From(httpRequest);
            logger.LogInformation(
                "platform billing callback received from CF-Connecting-IP {ConnectingIp}, "
                + "X-Forwarded-For {ForwardedFor}, remote address {RemoteIp}.",
                origin.ConnectingIp, origin.ForwardedFor, origin.RemoteIp);

            // #5162 — the DOOR is acquirer-shaped too, which ADR-0020's "four classes and one case" did not
            // account for: LiqPay POSTs form fields (data, signature), Monobank POSTs a JSON body whose
            // signature rides in the X-Sign header. Both reduce to the same pair the handler takes — a
            // payload and its signature — so the shape is read here rather than given a fifth seam. An
            // acquirer that carries them a THIRD way needs a change in this method; that is the honest
            // boundary, and it is stated so the next one does not discover it by writing four classes and
            // finding its callbacks rejected.
            var (data, signature) = await ReadCallbackAsync(httpRequest, ct);

            await handler.HandleAsync(new ReconcileBillingWebhookCommand(data, signature), ct);
            return Results.Ok();
        }).DisableAntiforgery();

        return app;
    }

    private const string MonobankSignatureHeader = "X-Sign";

    private static async Task<(string Data, string Signature)> ReadCallbackAsync(
        HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            return (form["data"].ToString(), form["signature"].ToString());
        }

        // The RAW body, read exactly as posted — not re-serialized. A signature is over bytes, so any
        // round-trip through a parser (key order, whitespace, escaping) would break verification for
        // reasons indistinguishable from a forgery.
        using var reader = new StreamReader(request.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);
        return (body, request.Headers[MonobankSignatureHeader].ToString());
    }

    private sealed class PlatformBillingEndpointsMarker;
}
