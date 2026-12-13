// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// The rule of «Мої запити» (MySeekRequests, #12147), apart from the reads so it is tested on its own: which group a request falls in, or none.
public static class MySeekRequestRows
{
    // «закінчується» (MySeekRequests): the board marks a request in its last days; three is the window the issue's stack plan names.
    public static readonly TimeSpan EndingWithin = TimeSpan.FromDays(3);

    // Null: the request is not listed. A request a teacher declined, or an acknowledged one with no session yet, has no line on the board.
    public static (MySeekRequestState State, DateTimeOffset? EndedAtUtc)? Classify(SessionInterestRequest request, DateTimeOffset now) => request.Status switch
    {
        // Past its 30 days but not swept yet: it is as good as faded (Renew refuses it too), and it fades on the day it ran out.
        RequestStatus.Open when request.IsDue(now) => (MySeekRequestState.Faded, request.ExpiresAtUtc),
        RequestStatus.Open when request.ExpiresAtUtc - now <= EndingWithin => (MySeekRequestState.Ending, null),
        RequestStatus.Open => (MySeekRequestState.Live, null),
        RequestStatus.Expired => (MySeekRequestState.Faded, request.ResolvedAtUtc ?? request.ExpiresAtUtc),
        RequestStatus.Acknowledged when request.LinkedSessionId is not null => (MySeekRequestState.SessionAppeared, request.ResolvedAtUtc),
        RequestStatus.ClassBooked => (MySeekRequestState.SessionAppeared, request.ResolvedAtUtc),
        RequestStatus.Declined when request.PractitionerId is null => (MySeekRequestState.DeclinedBySpace, request.ResolvedAtUtc),
        _ => null,
    };

    // «Марія Б.» (MySeekRequests): the first name and the initial of the last.
    public static string? ShortName(string? displayName)
    {
        var parts = displayName?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        return parts.Length switch
        {
            0 => null,
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.",
        };
    }
}
