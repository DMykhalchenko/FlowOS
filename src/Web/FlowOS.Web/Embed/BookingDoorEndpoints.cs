// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlowOS.Web.Embed;

// #7251, ADR-0024 §1/§4/§8 — what the loader on a studio's site needs before it draws the trigger: is
// there a widget for this studio, and in which colour. It is a SCRIPT, not JSON, on purpose: a classic
// <script> loads cross-origin without CORS, so the app's CORS allowlist is not touched for the widget
// (ADR-0024 §4). The script only hands a small object to the loader that asked for it.
public static partial class BookingDoorEndpoints
{
    public const string Path = "/embed/v1/door.js";

    // Short: a studio that removes its site, changes its colour or lapses must be seen within a minute.
    private const string CacheControl = "public, max-age=60";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static WebApplication MapBookingDoorEndpoints(this WebApplication app)
    {
        app.MapGet(Path, HandleAsync).AllowAnonymous().RequireRateLimiting("anonymous");
        return app;
    }

    internal static async Task<IResult> HandleAsync(
        HttpContext context, IEmbedFrameAncestors studios, string? studio, CancellationToken cancellationToken)
    {
        // The slug is echoed into a script, so its shape is checked before anything is done with it —
        // and JSON-encoded afterwards regardless.
        var slug = studio?.Trim().ToLowerInvariant() ?? string.Empty;
        var described = SlugShape().IsMatch(slug)
            ? await studios.DescribeAsync(slug, cancellationToken).ConfigureAwait(false)
            : null;

        // ONE answer for every reason there is no widget (unknown studio, not on Pro, no site declared,
        // the feature dark): a stranger must not learn which.
        object config = described is null
            ? new { available = false }
            : new { available = true, fill = described.ColourHex, ink = described.InkHex };

        var script =
            $"(function(w){{var r=w.__flowosBookingDoor;if(typeof r==='function')r({JsonSerializer.Serialize(slug, Json)},{JsonSerializer.Serialize(config, Json)});}})(window);";

        context.Response.Headers.CacheControl = CacheControl;
        return Results.Text(script, "text/javascript; charset=utf-8");
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,99}$")]
    private static partial Regex SlugShape();
}
