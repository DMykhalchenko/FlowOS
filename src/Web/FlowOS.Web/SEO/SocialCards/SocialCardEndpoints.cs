// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO.SocialCards;

/// <summary>
/// <c>GET /og/{kind}/{id}-{hash}.png</c> — the link card of a public page (#7545, owner D52-X20). Anonymous by nature: a crawler fetches it. The name carries the hash of what the card shows,
/// so the answer for a name never changes and is cached for a year; a name whose hash is not the page's current one is a 404.
/// </summary>
internal static class SocialCardEndpoints
{
    private const string Immutable = "public, max-age=31536000, immutable";

    internal static IEndpointRouteBuilder MapSocialCardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/og/{kind}/{file}", HandleAsync).AllowAnonymous();
        return endpoints;
    }

    internal static async Task<IResult> HandleAsync(string kind, string file, SocialCardService cards, CancellationToken cancellationToken)
    {
        if (!TryParse(kind, file, out var parsedKind, out var id, out var hash))
            return Results.NotFound();

        var png = await cards.GetAsync(parsedKind, id, hash, cancellationToken).ConfigureAwait(false);
        return png is null ? Results.NotFound() : new CachedPng(Results.Bytes(png, "image/png"));
    }

    // «{id}-{24 hex}.png»: the hash is the last 24 characters before «.png», behind the last «-»; the id (a slug may hold «-») is everything before it.
    internal static bool TryParse(string kind, string file, out SocialCardKind parsedKind, out string id, out string hash)
    {
        id = hash = string.Empty;
        parsedKind = default;

        if (!SocialCardKey.TryParseSlug(kind, out parsedKind) || !file.EndsWith(".png", StringComparison.Ordinal))
            return false;

        var stem = file[..^4];
        var split = stem.Length - SocialCardKey.HashLength - 1;
        if (split < 1 || stem[split] != '-')
            return false;

        hash = stem[(split + 1)..];
        id = stem[..split];
        return id.Length <= 200 && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    }

    // The card with its caching headers: it is named by its content, so it is final.
    private sealed class CachedPng(IResult inner) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.CacheControl = Immutable;
            httpContext.Response.Headers.XContentTypeOptions = "nosniff";
            return inner.ExecuteAsync(httpContext);
        }
    }
}
