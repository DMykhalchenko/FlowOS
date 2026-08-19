// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Admin;

public static class TenantIntegrationAdminEndpoints
{
    public const string PolicyName = "tenant.integrations.manage";
    private const string TenantIdClaimType = "tenant_id";
    private const string TenantIdAlternateClaimType = "tenantId";

    public static IServiceCollection AddTenantIntegrationAdminAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(PolicyName, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireRole(FlowOSRoles.Host);
            });
        });

        return services;
    }

    public static IEndpointRouteBuilder MapTenantIntegrationAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/admin/integrations")
            .RequireAuthorization(PolicyName)
            .WithTags("Tenant Integrations");

        group.MapGet("/", GetPage);
        group.MapGet("/status", GetStatusAsync);
        group.MapPost("/{provider}/{capability}/revoke", RevokeAsync);

        return endpoints;
    }

    public static bool CanManageTenantIntegrations(ClaimsPrincipal user)
        => user.Identity?.IsAuthenticated == true && user.IsInRole(FlowOSRoles.Host);

    public static bool TryGetTenantId(ClaimsPrincipal user, out TenantId tenantId)
    {
        var rawTenantId = user.FindFirstValue(TenantIdClaimType)
            ?? user.FindFirstValue(TenantIdAlternateClaimType);

        return TenantId.TryParse(rawTenantId, out tenantId);
    }

    // #1313 — the raw-HTML status page is superseded by the Blazor «Інтеграції» settings tab (view health +
    // revoke on the studio settings ring). This GET now redirects there so there is one integrations
    // surface; the JSON /status read and the POST revoke below stay for any programmatic caller.
    private static IResult GetPage() => Results.Redirect("/admin/settings?active=integrations");

    private static async Task<IResult> GetStatusAsync(
        ClaimsPrincipal user,
        TenantIntegrationAdminStatusQueryHandler handler,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(user, out var tenantId))
        {
            return Results.BadRequest(new { error = "tenant.context_required" });
        }

        var status = await handler.HandleAsync(
            new GetTenantIntegrationAdminStatusQuery(tenantId, DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);

        return Results.Ok(status);
    }

    private static async Task<IResult> RevokeAsync(
        ClaimsPrincipal user,
        [FromRoute] string provider,
        [FromRoute] string capability,
        DisableTenantIntegrationHandler handler,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantId(user, out var tenantId))
        {
            return Results.BadRequest(new { error = "tenant.context_required" });
        }

        if (!Enum.TryParse<ExternalProvider>(provider, ignoreCase: true, out var parsedProvider)
            || !Enum.TryParse<ExternalCapability>(capability, ignoreCase: true, out var parsedCapability))
        {
            return Results.BadRequest(new { error = "integration.route_invalid" });
        }

        var disabled = await handler.HandleAsync(
            new DisableTenantIntegrationCommand(tenantId, parsedProvider, parsedCapability, DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);

        return disabled ? Results.Redirect("/admin/settings?active=integrations") : Results.NotFound();
    }
}
