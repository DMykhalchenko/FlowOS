// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Payments;

internal static class PaymentEndpoints
{
    internal static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/payments").RequireAuthorization(AuthorizationPolicies.StudioStaff);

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
                    // #4544 — a tenant-admin checkout names the studio as payee. It is the venue's own
                    // charge unless an order already exists under this reference, in which case that
                    // order's payee wins (the handler reads it) — so a booking opened for a
                    // practitioner-owned class still charges through the practitioner's rail.
                    tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(request.ClientId), request.OrderId,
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

            // #4318 — decoding happens BEFORE the signature is checked (verification lives inside the
            // handler, which needs the order id to find the payment), so every parse here runs on input
            // from an unauthenticated caller. Unguarded, a `data` field that was not base64 threw
            // FormatException and answered 500 — observed on prod 2026-08-17T15:13Z, and each such Error
            // line pages the incidents topic through FlowOSProdAppErrors. A malformed payload is refused
            // the same way a forged signature is: 400, nothing read, nothing mutated.
            if (!TryReadLiqPayCallback(data, out var payload))
            {
                logger.LogWarning(
                    "LiqPay callback for tenant {TenantId} rejected: data is not base64-encoded JSON "
                    + "carrying order_id and status.", tenantId);
                return Results.BadRequest(new { error = "payment.invalid_payload" });
            }

            var result = await handler.HandleAsync(
                new ProcessLiqPayCallbackCommand(
                    tenant, data, signature, payload.OrderId, payload.Status, payload.FailureCode,
                    payload.CardToken, payload.CardMask, payload.CardBrand, payload.AmountKopecks), ct);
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
                    tenantId, PaymentClientId.ForCrmClient(request.ClientId), request.OrderId,
                    request.AmountKopecks, request.Description,
                    request.WebHookUrl, request.RedirectUrl, request.SaveCard, request.WalletId), ct);
            return Results.Ok(result);
        });

        // monobank webhook callback — no auth, signature-validated internally.
        // Always returns HTTP 200 after successful signature check to prevent monobank IP ban. The one
        // pre-signature exception is #4318's 400 on a body that is not a JSON object: monobank never
        // sends one, so refusing it cannot cost us a delivery, and parsing it would throw a 500 instead.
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

            // #4318 — the LiqPay hazard's twin, fixed with it rather than left for the next scanner: this
            // endpoint is anonymous too, and JsonDocument.Parse throws on a body that is not JSON, before
            // the X-Sign check downstream can refuse it.
            // #5887 — this parse is shared with ReconcileMonobankInvoicesHandler's replay sweep
            // (MonobankCallbackPayload), which has to reconstruct the same fields from a STORED raw
            // body with no HTTP request to read a header from. One parser, so a future field
            // addition/rename cannot silently diverge between the live and replayed paths.
            if (!MonobankCallbackPayload.TryParse(body, out var payload) || payload is null)
            {
                logger.LogWarning("monobank callback rejected: request body was not a JSON object.");
                return Results.BadRequest(new { error = "payment.invalid_payload" });
            }

            await handler.HandleAsync(new ProcessMonobankCallbackCommand(
                payload.InvoiceId, payload.Status, payload.FailureCode, body, xSign,
                payload.WalletCardToken, payload.WalletId, payload.WalletStatus, payload.WalletMaskedPan), ct);
            return Results.Ok();
        });

        // #6408 — monobank Tap-to-Phone result callback (callbackSuccess AND callbackFail point here). The body is
        // NOT read, parsed or logged: monobank's signature key is issued only through support (#6410), so the body
        // is as trustworthy as any anonymous POST — and it carries the payer's masked card number. The route pair
        // is the one the monobank terminal Start command generated, so the confirm resolves the payment
        // tenant-scoped from it; a forged or mismatched pair finds nothing. Settlement happens only on monobank's
        // own status answer (INV-PAY-023), rate-limited per payment. Every OUTCOME answers 200, not-applicable
        // included: a refusal would only teach monobank to retry a request nobody could change. An unexpected
        // failure (a lost concurrency race, the database) is left to surface as a 500 on purpose — a retried
        // callback only re-triggers the same idempotent, throttled read, and is the one thing that re-asks the bank.
        app.MapPost("/payments/mono-terminal/callback/{tenantId:guid}/{paymentId:guid}", async (
            Guid tenantId,
            Guid paymentId,
            HttpRequest httpRequest,
            ConfirmTerminalChargeHandler handler,
            ILogger<PaymentEndpointsMarker> logger,
            CancellationToken ct) =>
        {
            var origin = CallbackOrigin.From(httpRequest);
            logger.LogInformation(
                "monobank T2P callback received for tenant {TenantId} payment {PaymentId} from CF-Connecting-IP {ConnectingIp}, "
                + "X-Forwarded-For {ForwardedFor}, remote address {RemoteIp}.",
                tenantId, paymentId, origin.ConnectingIp, origin.ForwardedFor, origin.RemoteIp);

            var outcome = await handler.HandleAsync(
                new ConfirmTerminalChargeCommand(new TenantId(tenantId), new PaymentId(paymentId)), ct);
            logger.LogInformation("monobank T2P callback for payment {PaymentId}: {Outcome}.", paymentId, outcome);
            return Results.Ok();
        });

        return app;
    }

    /// <summary>
    /// #4318 — LiqPay's <c>data</c> field: base64 of a JSON object. Returns false for anything else,
    /// so the caller answers 400 instead of throwing. <c>order_id</c> and <c>status</c> are required —
    /// a payload missing either cannot identify a payment, and reading them as empty strings would send
    /// the handler looking for an order that was never named.
    /// </summary>
    private static bool TryReadLiqPayCallback(string data, out LiqPayCallbackPayload payload)
    {
        payload = LiqPayCallbackPayload.Empty;

        var buffer = new byte[data.Length];
        if (!Convert.TryFromBase64String(data, buffer, out var written))
            return false;

        if (!TryParseJsonObject(System.Text.Encoding.UTF8.GetString(buffer, 0, written), out var document))
            return false;

        using (document)
        {
            var root = document.RootElement;
            if (!root.TryGetProperty("order_id", out var order) || order.ValueKind != System.Text.Json.JsonValueKind.String
                || !root.TryGetProperty("status", out var status) || status.ValueKind != System.Text.Json.JsonValueKind.String)
                return false;

            payload = new LiqPayCallbackPayload(
                order.GetString() ?? string.Empty,
                status.GetString() ?? string.Empty,
                ReadString(root, "err_code"),
                // Present only on an action:pay + recurringbytoken:1 checkout's callback (#2296/DEC-067) —
                // LiqPay's reusable-token fields for a saved card.
                ReadString(root, "token"),
                ReadString(root, "sender_card_mask2"),
                ReadString(root, "sender_card_type"),
                // #5889 — a hryvnia decimal; anything else is "not reported", never a mismatch.
                root.TryGetProperty("amount", out var amount) && amount.ValueKind == System.Text.Json.JsonValueKind.Number
                    && amount.TryGetDecimal(out var hryvnias)
                        ? FlowOS.Modules.Payments.Application.Commands.ProviderReportedAmount.FromHryvnias(hryvnias)
                        : null);
            return true;
        }

        static string? ReadString(System.Text.Json.JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String
                ? value.GetString()
                : null;
    }

    /// <summary>
    /// Parses <paramref name="json"/> as a JSON OBJECT. A well-formed scalar (<c>5</c>, <c>"x"</c>) parses
    /// fine and then throws on the first property read, so the object check belongs here rather than at
    /// each call site.
    /// </summary>
    private static bool TryParseJsonObject(string json, out System.Text.Json.JsonDocument document)
    {
        document = null!;

        try
        {
            var parsed = System.Text.Json.JsonDocument.Parse(json);
            if (parsed.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                parsed.Dispose();
                return false;
            }

            document = parsed;
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private sealed record LiqPayCallbackPayload(
        string OrderId, string Status, string? FailureCode,
        string? CardToken, string? CardMask, string? CardBrand, long? AmountKopecks)
    {
        internal static readonly LiqPayCallbackPayload Empty =
            new(string.Empty, string.Empty, null, null, null, null, null);
    }

    private sealed class PaymentEndpointsMarker;
}

internal sealed record CheckoutRequest(
    Guid ClientId, string OrderId, long AmountKopecks,
    string Description, string CallbackUrl, string ReturnUrl, bool SaveCard = false);

internal sealed record MonoCheckoutRequest(
    Guid ClientId, string OrderId, long AmountKopecks,
    string Description, string WebHookUrl, string RedirectUrl, bool SaveCard = false, string? WalletId = null);
