using FlowOS.Modules.Platform.Application.Billing;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Platform;

internal static class PlatformBillingEndpoints
{
    internal static IEndpointRouteBuilder MapPlatformBillingEndpoints(this IEndpointRouteBuilder app)
    {
        // The authoritative async result path for platform billing (#3180d). Server-to-server webhook:
        // LiqPay POSTs form fields (data/signature) with no session and no antiforgery token — the
        // signature IS the authentication, verified inside the handler BEFORE any state mutation, so
        // antiforgery (a CSRF defence for cookie-authed browser forms) would only make the endpoint
        // unreachable (app.UseAntiforgery() would route the tokenless POST to the SPA shell instead of the
        // handler). Mirrors /payments/callback. Thin by design: all parsing, verification, correlation and
        // idempotency live in ReconcileBillingWebhookHandler.
        app.MapPost("/platform/billing/callback", async (
            [FromForm] string data,
            [FromForm] string signature,
            ReconcileBillingWebhookHandler handler,
            CancellationToken ct) =>
        {
            await handler.HandleAsync(new ReconcileBillingWebhookCommand(data, signature), ct);
            return Results.Ok();
        }).DisableAntiforgery();

        return app;
    }
}
