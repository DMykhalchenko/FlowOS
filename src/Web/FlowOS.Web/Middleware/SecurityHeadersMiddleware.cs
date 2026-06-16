using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;

namespace FlowOS.Web.Middleware;

internal sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly bool _isDevelopment;

    public SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment env)
    {
        _next = next;
        _isDevelopment = env.IsDevelopment();
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        // 'unsafe-inline' in style-src is required because RadzenDataGrid renders
        // inline style= attributes for column widths and virtual scroll positioning.
        // Remove when RadzenDataGrid is replaced with a native table component.
        headers["Content-Security-Policy"] =
            "default-src 'none'; " +
            "base-uri 'self'; " +
            "style-src 'self' 'unsafe-inline'; " +
            "script-src 'self'; " +
            "connect-src 'self'; " +
            "img-src 'self' data:; " +
            "font-src 'self'; " +
            "frame-ancestors 'none'";
        headers["X-Permitted-Cross-Domain-Policies"] = "none";

        // HSTS: only for non-Development — local dev uses plain HTTP and does not go through Cloudflare.
        // Cloudflare also enforces HSTS at the edge (configured in zone Edge Certificates settings),
        // but we set it here as defence-in-depth in case the origin is ever reached directly.
        if (!_isDevelopment)
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";

        await _next(context);
    }
}
