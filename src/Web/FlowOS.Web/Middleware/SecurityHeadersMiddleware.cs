namespace FlowOS.Web.Middleware;

internal sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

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

        await _next(context);
    }
}
