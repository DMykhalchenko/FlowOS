// SPDX-License-Identifier: Apache-2.0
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

    private static async Task<IResult> HandleAsync(
        string slug,
        Guid slotId,
        IPublicScheduleClient schedule,
        TimeProvider time,
        CancellationToken ct)
    {
        var lookup = await schedule.GetSlotDetailAsync(slug, slotId, ct).ConfigureAwait(false);
        if (lookup.Detail is not { } slot)
            return Results.NotFound();

        return Results.File(
            System.Text.Encoding.UTF8.GetBytes(IcalSlotRenderer.Render(slot, time.GetUtcNow())),
            "text/calendar; charset=utf-8",
            $"flowos-{slotId}.ics");
    }
}
