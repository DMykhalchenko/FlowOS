// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Presentation;

// #7631 (DEC-340 item 3) — the QR of the space link and of a class as a file. Anonymous like the pages they point at: the
// code carries only the public link, and a space or class that cannot be shown there answers 404 here too. The link
// carries the mark `qr` (DEC-341). The response is cached; the origin it encodes is the request's host, so the cache
// varies by host (policy `public-qr`).
internal static class QrEndpoints
{
    internal const string CachePolicy = "public-qr";

    internal static IEndpointRouteBuilder MapQrEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/s/{slug}/qr.svg", (string slug, HttpContext http, IPublicScheduleClient schedule, IPublicOrigin origin, CancellationToken ct) =>
            SpaceAsync(slug, png: false, http, schedule, origin, ct)).AllowAnonymous().CacheOutput(CachePolicy);
        app.MapGet("/s/{slug}/qr.png", (string slug, HttpContext http, IPublicScheduleClient schedule, IPublicOrigin origin, CancellationToken ct) =>
            SpaceAsync(slug, png: true, http, schedule, origin, ct)).AllowAnonymous().CacheOutput(CachePolicy);
        app.MapGet("/s/{slug}/book/{slotId:guid}/qr.svg", (string slug, Guid slotId, HttpContext http, IPublicScheduleClient schedule, IPublicOrigin origin, CancellationToken ct) =>
            ClassAsync(slug, slotId, png: false, http, schedule, origin, ct)).AllowAnonymous().CacheOutput(CachePolicy);
        app.MapGet("/s/{slug}/book/{slotId:guid}/qr.png", (string slug, Guid slotId, HttpContext http, IPublicScheduleClient schedule, IPublicOrigin origin, CancellationToken ct) =>
            ClassAsync(slug, slotId, png: true, http, schedule, origin, ct)).AllowAnonymous().CacheOutput(CachePolicy);
        return app;
    }

    internal static async Task<IResult> SpaceAsync(
        string slug, bool png, HttpContext http, IPublicScheduleClient schedule, IPublicOrigin origin, CancellationToken ct)
    {
        if (await schedule.GetStudioNapProfileAsync(slug, ct).ConfigureAwait(false) is null)
            return Results.NotFound();

        return Image(EntryPointLinks.SpaceLink(SiteOrigin(http, origin), slug, EntryPointLinks.Qr), png, $"flowos-{slug}-qr");
    }

    internal static async Task<IResult> ClassAsync(
        string slug, Guid slotId, bool png, HttpContext http, IPublicScheduleClient schedule, IPublicOrigin origin, CancellationToken ct)
    {
        if ((await schedule.GetSlotDetailAsync(slug, slotId, ct).ConfigureAwait(false)).Detail is null)
            return Results.NotFound();

        return Image(EntryPointLinks.ClassLink(SiteOrigin(http, origin), slug, slotId, EntryPointLinks.Qr), png, $"flowos-{slotId}-qr");
    }

    private static string SiteOrigin(HttpContext http, IPublicOrigin origin) =>
        origin.Origin($"{http.Request.Scheme}://{http.Request.Host}/").TrimEnd('/');

    private static IResult Image(string link, bool png, string fileName) =>
        png
            ? Results.File(QrCodeImages.Png(link), "image/png", $"{fileName}.png")
            : Results.Text(QrCodeImages.Svg(link), "image/svg+xml; charset=utf-8");
}
