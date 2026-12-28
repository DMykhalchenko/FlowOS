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
        return Results.Content(ProductionContent(baseUrl), "text/plain");
    }

    /// <summary>
    /// The AI crawlers the owner allows to read the public pages (ruling 2026-11-09, visibility baseline §6.1).
    /// Each is NAMED so the policy is stated by the application rather than implied by a missing line, and a
    /// CDN-prepended block (baseline §2.7) cannot be mistaken for it.
    /// </summary>
    internal static readonly IReadOnlyList<string> NamedAiAgents =
    [
        "GPTBot",
        "OAI-SearchBot",
        "ChatGPT-User",
        "ClaudeBot",
        "Claude-SearchBot",
        "Claude-User",
        "PerplexityBot",
        "Perplexity-User",
        "Google-Extended",
    ];

    /// <summary>
    /// What no crawler may fetch. Repeated in EVERY group: a crawler obeys only its most specific matching
    /// group, so a named group that said just <c>Allow: /</c> would open the booking, account and short-link
    /// paths to exactly the agents it names.
    /// </summary>
    internal static readonly IReadOnlyList<string> DisallowedPaths =
    [
        "/admin/",
        "/api/",
        "/account/",
        "/s/*/book/",
        "/s/*/buy/",
        "/p/*/buy/",
        "/events/*/book/",
        "/b/",
        "/gift/",
        "/m/",
    ];

    internal static string ProductionContent(string baseUrl)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var agent in NamedAiAgents.Append("*"))
        {
            sb.Append("User-agent: ").Append(agent).Append('\n');
            sb.Append("Allow: /\n");
            foreach (var path in DisallowedPaths)
                sb.Append("Disallow: ").Append(path).Append('\n');
            sb.Append('\n');
        }

        sb.Append("Sitemap: ").Append(baseUrl).Append("/sitemap.xml");
        return sb.ToString();
    }

    private static string ResolveBaseUrl(HttpRequest request, IConfiguration configuration) =>
        FlowOS.Web.Presentation.PublicOrigin.Resolve(configuration, request);
}
