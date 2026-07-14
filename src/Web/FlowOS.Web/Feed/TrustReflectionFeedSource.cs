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
// #2721 — the handler is resolved PER OPERATION from a fresh child scope (ADR-0014), never
// constructor-injected: a Scoped DbContext in Blazor Server lives for the whole CIRCUIT, so an injected
// handler shares one AttendanceDbContext with every component on screen and loses a race against them.
// It did: this source threw, SafeLoadAsync degraded it to empty, and the feed rendered calmly without the
// pending-reflection row — which is the ONLY door to /me/reflection/{id} (#2601), inside a window that
// closes in 24 hours and never reopens. A cell that lies quietly is worse than a cell that breaks.
internal sealed class TrustReflectionFeedSource
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventDetailClient _events;

    public TrustReflectionFeedSource(IServiceScopeFactory scopeFactory, IEventDetailClient events)
    {
        _scopeFactory = scopeFactory;
        _events = events;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        IReadOnlyList<PendingReflectionDto> pending;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<GetPendingReflectionsForSubjectQueryHandler>();
            pending = await handler.HandleAsync(
                new GetPendingReflectionsForSubjectQuery(
                    TrustSubjectRef.From(actorId), DateTimeOffset.UtcNow),
                CancellationToken.None).ConfigureAwait(false);
        }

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
