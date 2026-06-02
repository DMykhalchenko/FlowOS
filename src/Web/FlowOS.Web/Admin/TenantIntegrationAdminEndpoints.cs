using System.Net;
using System.Security.Claims;
using System.Text;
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
                policy.RequireRole(FlowOSRoles.StudioOwner, FlowOSRoles.StudioAdmin);
            });
        });

        return services;
    }

    public static IEndpointRouteBuilder MapTenantIntegrationAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/admin/integrations")
            .RequireAuthorization(PolicyName)
            .WithTags("Tenant Integrations");

        group.MapGet("/", GetPageAsync);
        group.MapGet("/status", GetStatusAsync);
        group.MapPost("/{provider}/{capability}/revoke", RevokeAsync);

        return endpoints;
    }

    public static bool CanManageTenantIntegrations(ClaimsPrincipal user)
        => user.Identity?.IsAuthenticated == true
           && (user.IsInRole(FlowOSRoles.StudioOwner) || user.IsInRole(FlowOSRoles.StudioAdmin));

    public static bool TryGetTenantId(ClaimsPrincipal user, out TenantId tenantId)
    {
        var rawTenantId = user.FindFirstValue(TenantIdClaimType)
            ?? user.FindFirstValue(TenantIdAlternateClaimType);

        return TenantId.TryParse(rawTenantId, out tenantId);
    }

    public static string RenderPage(TenantIntegrationAdminStatus status)
    {
        var html = new StringBuilder();
        html.AppendLine("<!doctype html>");
        html.AppendLine("<html lang=\"en\">");
        html.AppendLine("<head>");
        html.AppendLine("<meta charset=\"utf-8\">");
        html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        html.AppendLine("<title>Integration Status</title>");
        html.AppendLine("<style>");
        html.AppendLine("body{font-family:system-ui,-apple-system,Segoe UI,sans-serif;margin:0;background:#f6f7f9;color:#20242a}");
        html.AppendLine("main{max-width:1180px;margin:0 auto;padding:32px 20px}");
        html.AppendLine("h1{font-size:28px;margin:0 0 20px}");
        html.AppendLine("table{width:100%;border-collapse:collapse;background:#fff;border:1px solid #d9dee7}");
        html.AppendLine("th,td{padding:12px;border-bottom:1px solid #e7ebf0;text-align:left;font-size:14px;vertical-align:top}");
        html.AppendLine("th{background:#eef2f6;font-weight:650}");
        html.AppendLine(".status{font-weight:650}.ok{color:#146c43}.off{color:#6c757d}.err{color:#b42318}");
        html.AppendLine("button{padding:7px 12px;border:1px solid #9da8b8;background:#fff;border-radius:6px;cursor:pointer}");
        html.AppendLine("button:disabled{color:#8a94a3;cursor:not-allowed;background:#f3f4f6}");
        html.AppendLine("</style>");
        html.AppendLine("</head>");
        html.AppendLine("<body><main>");
        html.AppendLine("<h1>Integration Status</h1>");
        html.AppendLine("<table aria-label=\"Tenant integration status\">");
        html.AppendLine("<thead><tr><th>Provider</th><th>Capability</th><th>Connection</th><th>Last sync</th><th>Last error</th><th>Capability</th><th>Action</th></tr></thead>");
        html.AppendLine("<tbody>");

        foreach (var item in status.Integrations)
        {
            var statusClass = item.ConnectionStatus is "Active" ? "ok" : item.ConnectionStatus is "Error" ? "err" : "off";
            html.Append("<tr>");
            AppendCell(html, item.Provider);
            AppendCell(html, item.Capability);
            AppendCell(html, item.ConnectionStatus, $"status {statusClass}");
            AppendCell(html, item.LastSyncAt?.ToString("u") ?? "Never");
            AppendCell(html, item.LastError ?? "None");
            AppendCell(html, item.IsCapabilityEnabled ? "Enabled" : "Disabled");
            html.Append("<td>");
            html.Append("<form method=\"post\" action=\"");
            html.Append(WebUtility.HtmlEncode($"/admin/integrations/{item.Provider}/{item.Capability}/revoke"));
            html.Append("\">");
            html.Append("<button type=\"submit\"");
            if (!item.CanRevoke)
            {
                html.Append(" disabled");
            }

            html.Append(">Revoke</button></form></td>");
            html.AppendLine("</tr>");
        }

        html.AppendLine("</tbody></table>");
        html.AppendLine("</main></body></html>");
        return html.ToString();
    }

    private static async Task<IResult> GetPageAsync(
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

        return Results.Content(RenderPage(status), "text/html; charset=utf-8");
    }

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

        return disabled ? Results.Redirect("/admin/integrations") : Results.NotFound();
    }

    private static void AppendCell(StringBuilder html, string value, string? cssClass = null)
    {
        html.Append("<td");
        if (!string.IsNullOrWhiteSpace(cssClass))
        {
            html.Append(" class=\"");
            html.Append(WebUtility.HtmlEncode(cssClass));
            html.Append('"');
        }

        html.Append('>');
        html.Append(WebUtility.HtmlEncode(value));
        html.Append("</td>");
    }
}
