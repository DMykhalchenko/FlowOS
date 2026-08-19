// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Payments;

internal static class PaymentEndpoints
{
    internal static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/payments").RequireAuthorization();

        group.MapGet("/", async (
            [FromQuery] string? status,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            ClaimsPrincipal user,
            GetTenantPaymentsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            PaymentStatus? filter = Enum.TryParse<PaymentStatus>(status, ignoreCase: true, out var parsed) ? parsed : null;
            var payments = await handler.HandleAsync(new GetTenantPaymentsQuery(tenantId, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize), filter), ct);
            return Results.Ok(payments);
        });

        group.MapPost("/checkout", async (
            [FromBody] CheckoutRequest request,
            ClaimsPrincipal user,
            GenerateLiqPayCheckoutHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            // No try/catch here on purpose: `DomainProblemDetailsMiddleware` (Program.cs) already turns a
            // dot-namespaced InvalidOperationException into RFC 7807 with the right status and a localized
            // title, and catching it here would replace that with a bespoke `{ error }` body. Checked while
            // reviewing #3881, which read this endpoint as answering 500 to a domain refusal — it does not.
            var result = await handler.HandleAsync(
                new GenerateLiqPayCheckoutCommand(
                    tenantId, new PaymentClientId(request.ClientId), request.OrderId,
                    request.AmountKopecks, request.Description,
                    request.CallbackUrl, request.ReturnUrl, request.SaveCard), ct);
            return Results.Ok(result);
        });

        // Callback is unauthenticated — LiqPay posts it without a session.
        // Signature validation happens inside the handler before any state mutation.
        app.MapPost("/payments/callback", async (
            [FromForm] string data,
            [FromForm] string signature,
            [FromQuery] Guid tenantId,
            HttpRequest httpRequest,
            ProcessLiqPayCallbackHandler handler,
            ILogger<PaymentEndpointsMarker> logger,
            CancellationToken ct) =>
        {
            // #3967 — the origin of a callback was previously unreadable: Serilog recorded the request
            // but no address, so the first real LiqPay push (payment e4e69b48, 2026-08-12) had to be
            // ARGUED to be LiqPay's rather than read. First statement in the body, so a payload that
            // fails base64/JSON decoding or signature verification still leaves its origin on the
            // record — but NOT a request that fails form binding, which 400s before this runs.
            // Origin metadata only: the payload, the signature and the card fields are never logged.
            var origin = CallbackOrigin.From(httpRequest);
            logger.LogInformation(
                "LiqPay callback received for tenant {TenantId} from CF-Connecting-IP {ConnectingIp}, "
                + "X-Forwarded-For {ForwardedFor}, remote address {RemoteIp}.",
                tenantId, origin.ConnectingIp, origin.ForwardedFor, origin.RemoteIp);

            // TenantId is passed as a query param in the callback URL generated at checkout.
            var tenant = new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(tenantId);
            var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(data));
            using var doc = System.Text.Json.JsonDocument.Parse(decoded);
            var root = doc.RootElement;
            var orderId = root.GetProperty("order_id").GetString() ?? string.Empty;
            var status = root.GetProperty("status").GetString() ?? string.Empty;
            var failureCode = root.TryGetProperty("err_code", out var err) ? err.GetString() : null;

            // Present only on an action:pay + recurringbytoken:1 checkout's callback (#2296/DEC-067) —
            // LiqPay's reusable-token fields for a saved card.
            var cardToken = root.TryGetProperty("token", out var tok) ? tok.GetString() : null;
            var cardMask = root.TryGetProperty("sender_card_mask2", out var mask) ? mask.GetString() : null;
            var cardBrand = root.TryGetProperty("sender_card_type", out var type) ? type.GetString() : null;

            var result = await handler.HandleAsync(
                new ProcessLiqPayCallbackCommand(tenant, data, signature, orderId, status, failureCode, cardToken, cardMask, cardBrand), ct);
            return Results.Ok(result);
        }).DisableAntiforgery();
        // Server-to-server webhook: LiqPay POSTs form fields (data/signature) with no antiforgery token,
        // and the request is authenticated by the signature, not a session cookie — so antiforgery (CSRF
        // defence for cookie-authed browser forms) would only make the endpoint unreachable. Without this,
        // app.UseAntiforgery() silently routes the tokenless callback to the SPA shell instead of the
        // handler (caught by #2370's integration test). The monobank callback below reads the raw body
        // stream, so it has no form-binding antiforgery metadata and needs no equivalent.

        // monobank Acquiring: create invoice, return hosted checkout URL.
        group.MapPost("/mono/checkout", async (
            [FromBody] MonoCheckoutRequest request,
            ClaimsPrincipal user,
            CreateMonobankInvoiceHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var result = await handler.HandleAsync(
                new CreateMonobankInvoiceCommand(
                    tenantId, new PaymentClientId(request.ClientId), request.OrderId,
                    request.AmountKopecks, request.Description,
                    request.WebHookUrl, request.RedirectUrl, request.SaveCard, request.WalletId), ct);
            return Results.Ok(result);
        });

        // monobank webhook callback — no auth, signature-validated internally.
        // Always returns HTTP 200 after successful signature check to prevent monobank IP ban.
        app.MapPost("/payments/mono/callback", async (
            HttpRequest httpRequest,
            ProcessMonobankCallbackHandler handler,
            ILogger<PaymentEndpointsMarker> logger,
            CancellationToken ct) =>
        {
            // #3971 — mirrors the LiqPay origin line above (#3967): first statement in the body, so a
            // payload that fails signature verification still leaves its origin on the record.
            var origin = CallbackOrigin.From(httpRequest);
            logger.LogInformation(
                "monobank callback received from CF-Connecting-IP {ConnectingIp}, "
                + "X-Forwarded-For {ForwardedFor}, remote address {RemoteIp}.",
                origin.ConnectingIp, origin.ForwardedFor, origin.RemoteIp);

            var xSign = httpRequest.Headers["X-Sign"].FirstOrDefault() ?? string.Empty;
            var body = await new StreamReader(httpRequest.Body).ReadToEndAsync(ct);

            using var doc = System.Text.Json.JsonDocument.Parse(body);
            var root = doc.RootElement;
            var invoiceId = root.TryGetProperty("invoiceId", out var inv) ? inv.GetString() ?? string.Empty : string.Empty;
            var status = root.TryGetProperty("status", out var st) ? st.GetString() ?? string.Empty : string.Empty;
            var failureCode = root.TryGetProperty("errCode", out var err) ? err.GetString() : null;

            // Present only on invoices created with saveCardData (#2296/DEC-067) — a separate
            // tokenization-status notification monobank sends alongside (or instead of) a payment-status one.
            string? walletCardToken = null, walletId = null, walletStatus = null, walletMaskedPan = null;
            if (root.TryGetProperty("walletData", out var wallet) && wallet.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                walletCardToken = wallet.TryGetProperty("cardToken", out var cardTokenProp) ? cardTokenProp.GetString() : null;
                walletId = wallet.TryGetProperty("walletId", out var wid) ? wid.GetString() : null;
                walletStatus = wallet.TryGetProperty("status", out var ws) ? ws.GetString() : null;
                walletMaskedPan = wallet.TryGetProperty("maskedPan", out var mp) ? mp.GetString() : null;
            }

            await handler.HandleAsync(new ProcessMonobankCallbackCommand(
                invoiceId, status, failureCode, body, xSign,
                walletCardToken, walletId, walletStatus, walletMaskedPan), ct);
            return Results.Ok();
        });

        return app;
    }

    private sealed class PaymentEndpointsMarker;
}

internal sealed record CheckoutRequest(
    Guid ClientId, string OrderId, long AmountKopecks,
    string Description, string CallbackUrl, string ReturnUrl, bool SaveCard = false);

internal sealed record MonoCheckoutRequest(
    Guid ClientId, string OrderId, long AmountKopecks,
    string Description, string WebHookUrl, string RedirectUrl, bool SaveCard = false, string? WalletId = null);
