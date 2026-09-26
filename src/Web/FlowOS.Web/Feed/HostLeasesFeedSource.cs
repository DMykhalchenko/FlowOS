// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// «Оренда» (#4646) — the host leases this studio has offered or granted (DEC-094 rule 2 / DEC-098).
// New, not a fold: #4626 shipped the aggregate with no surface at all.
//
// Takes no window, like «Види абонементів»/«Товари»: a lease carries a span rather than an instant (so there is no
// axis to bound it by), and a venue holds a handful of leases — the whole tenant set loads and the feed's
// own search filters it.
internal sealed class HostLeasesFeedSource
{
    private readonly IHostLeaseClient _leases;
    private readonly TimeProvider _clock;
    private readonly IPersonAvatarClient _personAvatar;
    private readonly StudioTime _studioTime;

    public HostLeasesFeedSource(IHostLeaseClient leases, TimeProvider clock, IPersonAvatarClient personAvatar, StudioTime studioTime)
    {
        _leases = leases;
        _clock = clock;
        _personAvatar = personAvatar;
        _studioTime = studioTime;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var leases = await _leases.GetForStudioAsync(tenantId, cancellationToken).ConfigureAwait(false);

        var faces = await _personAvatar
            .GetManyAsync([.. leases.Select(l => new PlatformActorId(l.GranteeActorId)).Distinct()], cancellationToken)
            .ConfigureAwait(false);

        // The clock is captured ONCE per load and handed to every row, rather than each row reading it
        // again: expiry is a computed read (DEC-098), and two rows of one screen must not disagree about
        // whether the same instant has passed.
        return leases
            .Select(l => (IEventFeedItem)new HostLeaseFeedItem(l, now, _studioTime, faces.GetValueOrDefault(l.GranteeActorId)))
            .ToList();
    }
}
