// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// WHY a feed cell is empty (#2781) — so its assist can say the true reason instead of collapsing every
// empty into one message. An empty cell that cannot say why is indistinguishable from a broken one (the
// «empty cell lies» class, #2724): «Обране» told a student who follows people to "go find practitioners",
// which is only right when they follow no one.
//
// This is the reusable distinction the assist provider reads; FeedPage computes it (a data signal, never
// card mapping — the mapping stays in IFeedAssistProvider, FeedAssistRoutingGuardTests). Not every cell
// distinguishes yet — `Unknown` is the honest default that yields today's single card, and cells migrate
// to a real reason as they are touched (scope guard, #2781).
public enum FeedEmptyReason
{
    // The cell does not (or cannot yet) tell the two apart — assist falls back to its single default card.
    Unknown,

    // The subject has configured no upstream that could ever fill this cell: «Обране» — follows nobody.
    // The move is to acquire sources (find practitioners to follow).
    NoSources,

    // The subject HAS upstream (follows people / holds the thing), but none of it is in-window right now:
    // «Обране» — follows people, but they have nothing open. The move is NOT "find more" — it is to wait,
    // or look wider (Discover). Telling them to find more would be wrong.
    HasSourcesButQuiet,
}
