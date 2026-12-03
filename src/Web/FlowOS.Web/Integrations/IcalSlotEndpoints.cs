// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using FlowOS.Web.Presentation;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Integrations;

// #9046 — «Додати в календар» on the booking confirmation: the booked class as a one-event .ics. Anonymous
// by design, like the page it hangs off: the document carries only what /s/{slug}/book/{slotId} already
// shows to anyone (IcalSlotRenderer), and a slot that cannot be shown there answers 404 here too.
internal static class IcalSlotEndpoints
{
    internal static IEndpointRouteBuilder MapIcalSlotEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/s/{slug}/book/{slotId:guid}/calendar.ics", HandleAsync).AllowAnonymous();
        return app;
    }

    internal static async Task<IResult> HandleAsync(
        string slug,
        Guid slotId,
        string? b,
        HttpContext http,
        IPublicScheduleClient schedule,
        IBookingPersonalLinkClient personalLinks,
        IPublicOrigin origin,
        TimeProvider time,
        CancellationToken ct)
    {
        var lookup = await schedule.GetSlotDetailAsync(slug, slotId, ct).ConfigureAwait(false);
        if (lookup.Detail is not { } slot)
            return Results.NotFound();

        // D52-X53 (#11913): every file names the class in FlowOS, so the calendar reminds and opens it (after sign-in, if needed).
        var siteOrigin = origin.Origin($"{http.Request.Scheme}://{http.Request.Host}/").TrimEnd('/');
        var classLink = $"{siteOrigin}/me/event/{slotId}";

        // The guest's personal link rides along only for a token that names a booking of THIS class: the endpoint is anonymous, and
        // a link taken from the query unchecked would let anyone put an address of their choosing into a calendar file.
        string? personalLink = null;
        if (!string.IsNullOrEmpty(b)
            && await personalLinks.FindAsync(b, ct).ConfigureAwait(false) is { IsCancelled: false } booking
            && booking.SlotId == slotId)
        {
            personalLink = $"{siteOrigin}/b/{b}";
        }

        // #12032: the file names where the class is, as the booking page's route and Google link do.
        var nap = await schedule.GetStudioNapProfileAsync(slug, ct).ConfigureAwait(false);

        return Results.File(
            System.Text.Encoding.UTF8.GetBytes(IcalSlotRenderer.Render(slot, time.GetUtcNow(), personalLink, classLink, nap)),
            "text/calendar; charset=utf-8",
            $"flowos-{slotId}.ics");
    }
}
