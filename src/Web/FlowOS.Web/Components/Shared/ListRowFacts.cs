// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #8757 — what the shared list row of the ListRow board draws: a name, an optional detail line, an amount, and the pill's move.
// A projection that returns this from <see cref="IEventFeedItem.ListRow"/> is drawn by FlowListRow instead of the old card.
// Action is the move the row ASKS for; whether the viewer may take it is the host's call (it passes the callback or does not).
public sealed record ListRowFacts(string Name, string? Detail, string? Amount, FeedRowAction? Action = null, string? Age = null)
{
    private const string Separator = " · ";

    /// <summary>The detail line: the non-empty parts in order, joined by «·»; null when none is left.</summary>
    public static string? JoinDetail(params string?[] parts) =>
        parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray() is { Length: > 0 } kept ? string.Join(Separator, kept) : null;
}
