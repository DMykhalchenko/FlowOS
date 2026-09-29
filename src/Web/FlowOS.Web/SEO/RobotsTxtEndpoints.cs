// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO;

internal static class RobotsTxtEndpoints
{
    internal static IEndpointRouteBuilder MapRobotsTxtEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/robots.txt", Handle).AllowAnonymous();
        return endpoints;
    }

    private static IResult Handle(HttpRequest request, IConfiguration configuration, IHostEnvironment environment)
    {
        // #3783 — a non-production environment must say so to every crawler, by environment, not by a
        // hand-edited file on one stand. `Disallow: /` here is the whole answer for a stand: it carries
        // real studio/practitioner content (real address, real phone, real founder text) that must never
        // compete with production in search, and there is nothing on a stand worth a Sitemap pointer.
        if (!environment.IsProduction())
        {
            const string nonProductionContent = """
                User-agent: *
                Disallow: /
                """;
            return Results.Content(nonProductionContent, "text/plain");
        }

        var baseUrl = ResolveBaseUrl(request, configuration);
        var content = $"""
            User-agent: *
            Allow: /
            Disallow: /admin/
            Disallow: /api/
            Disallow: /account/
            Disallow: /s/*/book/
            Disallow: /s/*/buy/
            Disallow: /events/*/book/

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
