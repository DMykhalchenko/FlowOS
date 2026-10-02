// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// «Оренда приміщень» (#5953) — the host leases studios have offered or granted to THIS practitioner, folding
// the retired /practitioner/host-leases page. The mirror of HostLeasesFeedSource, keyed on the ACTOR: a
// practitioner leasing from three studios is the normal case (DEC-098), and the party that must answer an
// offer may hold no tenant at all.
//
// Takes no window, like «Оренда»/«Запити»: a lease carries a span rather than an instant, so there is no
// axis to bound it by, and a practitioner holds a handful of leases — the whole set loads and the feed's
// own search filters it.
internal sealed class LeasedHallsFeedSource
{
    private readonly IHostLeaseClient _leases;
    private readonly TimeProvider _clock;
    private readonly StudioTime _studioTime;

    public LeasedHallsFeedSource(IHostLeaseClient leases, TimeProvider clock, StudioTime studioTime)
    {
        _leases = leases;
        _clock = clock;
        _studioTime = studioTime;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // The clock is captured ONCE per load and handed to every row rather than read per row: expiry is
        // a computed read (DEC-098), and two rows of one screen must not disagree about whether the same
        // instant has passed.
        var now = _clock.GetUtcNow();
        var leases = await _leases.GetForGranteeAsync(actorId, cancellationToken).ConfigureAwait(false);

        // Every status, like «Оренда» and unlike «Запити»: a practitioner needs the live grants (which
        // hall may I create in, until when, at what rate) as much as the unanswered offers, and the row
        // they just declined must not vanish from under their hand. ATTENTION orders the cell instead —
        // see FeedPage's sort for this role.
        return [.. leases.Select(l => (IEventFeedItem)new LeasedHallFeedItem(l, now, _studioTime))];
    }
}
