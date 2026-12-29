// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Security;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Media;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Entitlements;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Shop;

internal static class ShopEndpoints
{
    internal static IEndpointRouteBuilder MapShopEndpoints(this IEndpointRouteBuilder app)
    {
        // #3181 — Shop is a Pro capability: the whole group is gated FIRST, so a non-Pro studio gets 403
        // before any product handler runs. The feed cell's absence and the admin-page redirect are UX; this
        // is the security boundary.
        var products = app.MapGroup("/products").RequireAuthorization().AddEndpointFilter<ProEntitlementEndpointFilter>();

        products.MapGet("/", async ([FromQuery] int page, [FromQuery] int pageSize, ClaimsPrincipal user, GetTenantProductsQueryHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            return Results.Ok(await handler.HandleAsync(new GetTenantProductsQuery(tenantId, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)), ct));
        }).CacheOutput("tenant-products");

        products.MapPost("/", async ([FromBody] CreateProductRequest req, ClaimsPrincipal user, CreateProductHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var dto = await handler.HandleAsync(new CreateProductCommand(tenantId, req.Name, req.Category, req.PriceKopecks, req.Stock), ct);
            return Results.Created($"/products/{dto.Id}", dto);
        });

        // Upload a product image: store the bytes (a public key of the space, #13784: a guest reads it on /s/{slug}/shop) and set
        // the resulting MediaRef on the product. The image is then served via GET /media/{ref}.
        products.MapPost("/{id:guid}/image", async (Guid id, IFormFile? file, ClaimsPrincipal user, MediaUploadService uploads, SetProductImageHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            if (file is null)
                return Results.BadRequest(new { error = "media.upload_file_required" });

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);

            var image = await uploads.UploadAsync(new MediaContent(buffer.ToArray(), file.ContentType), MediaScope.ForPublicTenant(tenantId), ct);
            var dto = await handler.HandleAsync(new SetProductImageCommand(tenantId, new ProductId(id), image), ct);
            return Results.Ok(dto);
        }).DisableAntiforgery();

        products.MapDelete("/{id:guid}/image", async (Guid id, ClaimsPrincipal user, ClearProductImageHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var dto = await handler.HandleAsync(new ClearProductImageCommand(tenantId, new ProductId(id)), ct);
            return Results.Ok(dto);
        });

        var orders = app.MapGroup("/orders").RequireAuthorization(AuthorizationPolicies.StudioStaff).AddEndpointFilter<ProEntitlementEndpointFilter>();

        orders.MapGet("/", async ([FromQuery] int page, [FromQuery] int pageSize, ClaimsPrincipal user, GetTenantOrdersQueryHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            return Results.Ok(await handler.HandleAsync(new GetTenantOrdersQuery(tenantId, PageRequest.Of(page, pageSize == 0 ? PageRequest.DefaultPageSize : pageSize)), ct));
        });

        orders.MapPost("/", async ([FromBody] PlaceOrderRequest req, ClaimsPrincipal user, PlaceOrderHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var dto = await handler.HandleAsync(
                new PlaceOrderCommand(tenantId, new ShopClientId(req.ClientId),
                    req.Items.Select(i => new OrderItemRequest(i.ProductId, i.Quantity)).ToList()), ct);
            return Results.Created($"/orders/{dto.Id}", dto);
        });

        orders.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, CancelOrderHandler handler, CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });
            var dto = await handler.HandleAsync(new CancelOrderCommand(tenantId, new OrderId(id)), ct);
            return Results.Ok(dto);
        });

        return app;
    }
}

internal sealed record CreateProductRequest(string Name, string Category, long PriceKopecks, int Stock);
internal sealed record OrderItemRequestDto(Guid ProductId, int Quantity);
internal sealed record PlaceOrderRequest(Guid ClientId, IReadOnlyList<OrderItemRequestDto> Items);
