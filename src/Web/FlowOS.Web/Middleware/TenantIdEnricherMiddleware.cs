// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;

namespace FlowOS.Web.Middleware;

internal sealed class TenantIdEnricherMiddleware
{
    private readonly RequestDelegate _next;

    public TenantIdEnricherMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var tenantId = context.User.FindFirstValue("tenant_id") ?? "anonymous";

        using (Serilog.Context.LogContext.PushProperty("TenantId", tenantId))
        {
            await _next(context);
        }
    }
}
