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
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var rawId = context.User.FindFirstValue("tenant_id")
                ?? context.User.FindFirstValue("tenantId");

            if (rawId is not null && TenantId.TryParse(rawId, out var tenantId))
            {
                var status = await tenantStatusQuery.GetStatusAsync(tenantId, context.RequestAborted)
                    .ConfigureAwait(false);

                if (status == TenantStatus.Suspended)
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
                    return;
                }
            }
        }

        await _next(context);
    }
}
