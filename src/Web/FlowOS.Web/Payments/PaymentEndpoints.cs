using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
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

            var result = await handler.HandleAsync(
                new GenerateLiqPayCheckoutCommand(
                    tenantId, new PaymentClientId(request.ClientId), request.OrderId,
                    request.AmountKopecks, request.Description,
                    request.CallbackUrl, request.ReturnUrl), ct);
            return Results.Ok(result);
        });

        // Callback is unauthenticated — LiqPay posts it without a session.
        // Signature validation happens inside the handler before any state mutation.
        app.MapPost("/payments/callback", async (
            [FromForm] string data,
            [FromForm] string signature,
            [FromQuery] Guid tenantId,
            ProcessLiqPayCallbackHandler handler,
            CancellationToken ct) =>
        {
            // TenantId is passed as a query param in the callback URL generated at checkout.
            var tenant = new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(tenantId);
            var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(data));
            using var doc = System.Text.Json.JsonDocument.Parse(decoded);
            var root = doc.RootElement;
            var orderId = root.GetProperty("order_id").GetString() ?? string.Empty;
            var status = root.GetProperty("status").GetString() ?? string.Empty;
            var failureCode = root.TryGetProperty("err_code", out var err) ? err.GetString() : null;

            var result = await handler.HandleAsync(
                new ProcessLiqPayCallbackCommand(tenant, data, signature, orderId, status, failureCode), ct);
            return Results.Ok(result);
        });

        return app;
    }
}

internal sealed record CheckoutRequest(
    Guid ClientId, string OrderId, long AmountKopecks,
    string Description, string CallbackUrl, string ReturnUrl);
