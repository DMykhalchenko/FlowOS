// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Options;

namespace FlowOS.Web.SEO.IndexNow;

/// <summary>
/// Serves the IndexNow key file at <c>/{key}.txt</c> (#5628) — the proof of domain control the protocol
/// requires before it will accept a submission.
/// </summary>
internal static class IndexNowKeyEndpoints
{
    internal static IEndpointRouteBuilder MapIndexNowKeyEndpoint(this IEndpointRouteBuilder endpoints)
    {
        var options = endpoints.ServiceProvider.GetRequiredService<IOptions<IndexNowOptions>>().Value;

        // Not registered at all when there is no key, rather than registered and answering 404. A route
        // that exists and refuses is indistinguishable from a route that exists and is broken; a route
        // that was never mapped is at least honest about the feature being off.
        if (!options.IsConfigured)
            return endpoints;

        // The literal key is baked into the route rather than matched inside the handler, so any OTHER
        // "/something.txt" keeps falling through to whatever serves it today. A `/{key}.txt` catch-all
        // would quietly capture every future top-level .txt file on the site — including robots.txt if
        // it were ever served that way.
        // The body is the SAME string the route was built from, deliberately. Reading the key back out
        // of IOptions at request time would look more responsive to a configuration reload and would in
        // fact be worse: the ROUTE cannot change without re-mapping, so a reloaded key would be served
        // at the old key's address — the one state the protocol cannot tolerate, since it validates by
        // fetching /{key}.txt and comparing. Changing the key therefore requires a restart, which is
        // stated here rather than discovered from a 403 on the submission.
        var key = options.Key;

        endpoints.MapGet($"/{key}.txt", () => Results.Text(key, "text/plain; charset=utf-8"))
            .AllowAnonymous()
            .ExcludeFromDescription();

        return endpoints;
    }
}
