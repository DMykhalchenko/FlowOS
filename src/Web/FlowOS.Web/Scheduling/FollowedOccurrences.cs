// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Feed;

namespace FlowOS.Web.Scheduling;

// The two legs of «Обране» that already know the public rules — followed people and followed spaces — read once each, merged by occurrence.
internal sealed class FollowedOccurrences : IFollowedOccurrences
{
    private readonly FollowedActorsIntentFeedSource _people;
    private readonly FollowedStudiosFeedSource _studios;

    public FollowedOccurrences(FollowedActorsIntentFeedSource people, FollowedStudiosFeedSource studios)
    {
        _people = people;
        _studios = studios;
    }

    public async Task<IReadOnlyList<FollowedOccurrence>> ListAsync(PlatformActorId follower, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var fromPeople = await _people.GetAsync(follower, fromUtc, toUtc, cancellationToken).ConfigureAwait(false);
        var fromStudios = await _studios.GetAsync(follower, fromUtc, toUtc, cancellationToken).ConfigureAwait(false);

        return fromPeople.Concat(fromStudios)
            .DistinctBy(i => i.SlotId)
            .Select(i => new FollowedOccurrence(i.SlotId, i.StartUtc))
            .ToList();
    }
}
