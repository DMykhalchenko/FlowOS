using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// The pending-reflection rows of «Актуальне» (#2601) — the door to the trust form, which had none.
//
// Attendance knows WHICH acts still want an answer; Scheduling knows what the class was CALLED and
// where. Neither may reach into the other, so the two are joined here, in Web — the composition root is
// the one place the modules are allowed to meet (#1904, ADR-0015 pending).
internal sealed class TrustReflectionFeedSource
{
    private readonly GetPendingReflectionsForSubjectQueryHandler _pending;
    private readonly IEventDetailClient _events;

    public TrustReflectionFeedSource(
        GetPendingReflectionsForSubjectQueryHandler pending, IEventDetailClient events)
    {
        _pending = pending;
        _events = events;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        var pending = await _pending.HandleAsync(
            new GetPendingReflectionsForSubjectQuery(
                TrustSubjectRef.From(actorId), DateTimeOffset.UtcNow),
            CancellationToken.None).ConfigureAwait(false);

        var items = new List<IEventFeedItem>();
        foreach (var reflection in pending)
        {
            // The act was sealed inside the caller's window or it does not belong on this axis. The 24h
            // reflection window is shorter than Актуальне's past week, so in practice this drops nothing —
            // but the feed asked for a span, and a source that ignores the span it was given is a source
            // that will one day leak a row into a window that never asked for it.
            if (reflection.SealedAt < from || reflection.SealedAt >= to)
                continue;

            var recap = await _events.GetAsync(reflection.SlotId, CancellationToken.None).ConfigureAwait(false);

            items.Add(new TrustReflectionFeedItem(
                reflection.OccurrenceId,
                reflection.SlotId,
                recap?.Title ?? reflection.Discipline ?? string.Empty,
                recap?.StudioName ?? string.Empty,
                reflection.SealedAt));
        }

        return items;
    }
}
