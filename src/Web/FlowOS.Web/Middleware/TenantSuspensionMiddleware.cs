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
}
