// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Help;

namespace FlowOS.Web.SEO;

internal static class LlmsTxtEndpoints
{
    internal static IEndpointRouteBuilder MapLlmsTxtEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/llms.txt", Handle).AllowAnonymous();
        return endpoints;
    }

    // Production only, for the reason /robots.txt is environment-keyed (#3783): a stand carries real
    // content that must not compete with production, and has nothing worth advertising to an agent.
    private static IResult Handle(HttpRequest request, IConfiguration configuration, IHostEnvironment environment, IHelpCatalogue help) =>
        environment.IsProduction()
            ? Results.Content(
                LlmsTxtBuilder.Build(FlowOS.Web.Presentation.PublicOrigin.Resolve(configuration, request), help.All),
                "text/markdown; charset=utf-8")
            : Results.NotFound();
}
