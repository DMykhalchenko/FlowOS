namespace FlowOS.Web.SEO;

internal static class RobotsTxtEndpoints
{
    internal static IEndpointRouteBuilder MapRobotsTxtEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/robots.txt", Handle).AllowAnonymous();
        return endpoints;
    }

    private static IResult Handle(HttpRequest request, IConfiguration configuration)
    {
        var baseUrl = ResolveBaseUrl(request, configuration);
        var content = $"""
            User-agent: *
            Allow: /
            Disallow: /admin/
            Disallow: /api/
            Disallow: /account/
            Disallow: /dashboard
            Disallow: /s/*/book/

            Sitemap: {baseUrl}/sitemap.xml
            """;

        return Results.Content(content, "text/plain");
    }

    private static string ResolveBaseUrl(HttpRequest request, IConfiguration configuration)
    {
        var configured = configuration["Seo:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.TrimEnd('/');
        return $"{request.Scheme}://{request.Host}";
    }
}
