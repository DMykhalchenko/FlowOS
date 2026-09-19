// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// «Запити» (#5655, split out of #5609) — the collaboration requests this practitioner SENT to studios and
// nobody has answered yet. New, not a fold: #4785/#5609 gave the request a place to be made and a place to
// be seen, but only on the tile of the studio it was sent to.
//
// Takes no window, like «Оренда»/«Види абонементів»: a request carries the instant it was sent rather than a span to
// bound by, and a practitioner holds a handful of collaborations — the whole set loads and the feed's own
// search filters it.
internal sealed class CollaborationRequestsFeedSource
{
    private readonly ICollaborationClient _collaborations;
    private readonly StudioTime _studioTime;

    public CollaborationRequestsFeedSource(ICollaborationClient collaborations, StudioTime studioTime)
    {
        _collaborations = collaborations;
        _studioTime = studioTime;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var own = await _collaborations.GetOwnCollaborationsAsync(actorId, cancellationToken).ConfigureAwait(false);

        // BOTH facts, not just the status. An Invited row the STUDIO sent is this practitioner's to answer,
        // not to withdraw (StudioCollaboration.Withdraw → RequireInitiator, DEC-129), so a cell whose one
        // dock key is «Скасувати пропозицію» must not carry it — the key would be offered and then refused.
        // The same pair is what FindSpacePage seeds its own sent-state from (#5609).
        return own
            .Where(c => c.Status == nameof(CollaborationStatus.Invited)
                && c.InitiatedBy == CollaborationPartyRole.Practitioner)
            .OrderByDescending(c => c.InvitedAt)
            .Select(c => (IEventFeedItem)new CollaborationRequestFeedItem(c, _studioTime))
            .ToList();
    }
}
