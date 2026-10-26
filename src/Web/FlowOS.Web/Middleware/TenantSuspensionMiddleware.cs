// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Web.Middleware;

internal sealed class TenantSuspensionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantSuspensionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, ITenantStatusQuery tenantStatusQuery)
    {
        // Allow sign-out and the unavailable page itself to avoid redirect loops
        var path = context.Request.Path;
        if (path.StartsWithSegments("/account/tenant-unavailable") ||
            path.StartsWithSegments("/account/sign-out") ||
            path.StartsWithSegments("/account/logout"))
        {
            await _next(context);
            return;
        }

        if (context.User.Identity?.IsAuthenticated == true)
        {
            var rawId = context.User.FindFirstValue("tenant_id")
                ?? context.User.FindFirstValue("tenantId");

            if (rawId is not null && TenantId.TryParse(rawId, out var tenantId))
            {
                var status = await tenantStatusQuery.GetStatusAsync(tenantId, context.RequestAborted)
                    .ConfigureAwait(false);

                // DEC-296 item 4 — a suspended space's owner may LOOK: a GET of the fixed set passes, every other
                // request is cut as before. Nothing else is let through on purpose — not the Blazor circuit
                // (`/_blazor`, a POST), so the page is the server-rendered read and no handler in it can write.
                if (status is TenantStatus.Suspended && IsReadOnlyView(context.Request))
                {
                    await _next(context);
                    return;
                }

                if (status is TenantStatus.Suspended or TenantStatus.Deactivated)
                {
                    var accept = context.Request.Headers.Accept.ToString();
                    if (accept.Contains("text/html", StringComparison.OrdinalIgnoreCase))
                    {
                        context.Response.Redirect("/account/tenant-unavailable?state=suspended");
                    }
                    else
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        context.Response.ContentType = "application/problem+json";
                        await context.Response.WriteAsJsonAsync(new
                        {
                            status = 403,
                            title = "Tenant is suspended.",
                            type = "https://flowos.app/errors/tenant.suspended",
                            errorCode = "tenant.suspended"
                        }, context.RequestAborted).ConfigureAwait(false);
                    }
                    return;
                }
            }
        }

        await _next(context);
    }

    // The schedule, the students, the payments and the history — the list pages and the one student card; the
    // forms under them (`/new`, `/edit`, `/import`, `/checkout`) are writes wearing a GET and stay cut.
    private static readonly string[] ReadOnlyPages = ["/admin/schedule", "/admin/crm", "/admin/payments", "/me/history"];

    private const string StudentCardPrefix = "/admin/crm/";

    internal static bool IsReadOnlyView(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
            return false;

        var path = request.Path.Value?.TrimEnd('/') ?? string.Empty;
        if (ReadOnlyPages.Contains(path, StringComparer.OrdinalIgnoreCase))
            return true;

        return path.StartsWith(StudentCardPrefix, StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(path.AsSpan(StudentCardPrefix.Length), out _);
    }
}
