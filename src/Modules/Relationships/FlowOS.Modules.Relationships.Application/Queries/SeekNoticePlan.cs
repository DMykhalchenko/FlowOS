// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

/// <summary>
/// One date of a class that can be booked now. <see cref="Offer"/> is the series, or the class itself when it has none;
/// <see cref="OfferedAtUtc"/> is when that series or class was FIRST opened, so a new date of an old series is not news.
/// </summary>
public sealed record SeekCandidate(Guid Offer, DateTimeOffset OfferedAtUtc, Guid SlotId, DateTimeOffset StartsAtUtc, OfferedClass Class);

/// <summary>What one person is told now (D52-X63q): at most one notice in 7 days, up to three classes, each only once.</summary>
public static class SeekNoticePlan
{
    public const int MaxClasses = SeekMatchNotice.MaxItems;
    public static readonly TimeSpan Between = TimeSpan.FromDays(7);

    /// <param name="requests">The requests of ONE student.</param>
    /// <param name="candidates">Published, listed, not confidential, with a free place, in the next 14 days.</param>
    public static IReadOnlyList<SeekNoticeItem> For(
        IReadOnlyList<SessionInterestRequest> requests,
        IReadOnlyList<SeekCandidate> candidates,
        IReadOnlySet<Guid> alreadyTold,
        DateTimeOffset? lastToldAtUtc,
        DateTimeOffset now)
    {
        if (lastToldAtUtc is { } last && now - last < Between)
            return [];

        var items = new List<SeekNoticeItem>();
        var taken = new HashSet<Guid>(alreadyTold);

        // Nearest date first: «Записатися» of a series opens its nearest matching date.
        foreach (var candidate in candidates.OrderBy(c => c.StartsAtUtc).ThenBy(c => c.SlotId))
        {
            if (items.Count == MaxClasses || taken.Contains(candidate.Offer))
                continue;

            // Only what appeared after the request was sent: «повідомимо, коли зʼявиться».
            var request = requests
                .Where(r => !r.IsDue(now) && candidate.OfferedAtUtc > r.RequestedAtUtc && SeekMatching.Matches(r, candidate.Class))
                .OrderBy(r => r.RequestedAtUtc)
                .FirstOrDefault();
            if (request is null)
                continue;

            items.Add(new SeekNoticeItem(request.Id, candidate.Offer, candidate.SlotId));
            taken.Add(candidate.Offer);
        }

        return items;
    }
}
