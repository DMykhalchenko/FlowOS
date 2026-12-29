// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #8757 — what the shared list row of the ListRow board draws: a name, an optional detail line, an amount, and the pill's move.
// At/Mark/Struck (#7354, board Payments): a history row of «Оплати» leads with the time, ends with the method mark («К», «М», «↩») and the amount, struck through when the money went back.
// AtFormat (#7354, board RentLedger): how At is written in the lead column — «ddd HH:mm» on a row that asks, «ddd» on a history row; null is «HH:mm». Word replaces the amount with
// a green word («безкоштовно»); DetailAlert draws the detail line in the terracotta («пізнє скасування»).
// Stacked (#11665, board FeedInterest): the time leads when there is one (a session request has none, D52-X63l), the detail stands UNDER the name, and Word is the state the row waits in («очікує»), in the rose ink.
// A projection that returns this from <see cref="IEventFeedItem.ListRow"/> is drawn by FlowListRow instead of the old card.
// Status (#13661, board FeedOrders): the row is one of a list of states — Word stands at its end in that ink, over a disc and two lines.
// Asks (#12603, board TeacherPaymentsGift): a row that asks for something its sheet settles — the ₴ ring, the whole ask over the detail, a chevron and no pill.
// Action is the move the row ASKS for; whether the viewer may take it is the host's call (it passes the callback or does not).
public sealed record ListRowFacts(
    string Name,
    string? Detail,
    string? Amount,
    FeedRowAction? Action = null,
    string? Age = null,
    DateTimeOffset? At = null,
    string? Mark = null,
    string? MarkLabel = null,
    bool Struck = false,
    string? AtFormat = null,
    string? Word = null,
    bool DetailAlert = false,
    bool Stacked = false,
    bool Asks = false,
    RowWordTone? Status = null)
{
    private const string Separator = " · ";

    /// <summary>The detail line: the non-empty parts in order, joined by «·»; null when none is left.</summary>
    public static string? JoinDetail(params string?[] parts) =>
        parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray() is { Length: > 0 } kept ? string.Join(Separator, kept) : null;
}
