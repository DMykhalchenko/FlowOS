// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// The [from, to) window each feed cell is loaded over. Lifted out of FeedPage (#6172) because the
// header search loads every cell the actor reaches, and a search over a DIFFERENT span than the cell
// itself shows would find rows the cell then cannot display — the dishonesty page-canon §6 warns about.
// One rule, two callers.
public static class FeedWindowPolicy
{
    // «Оплати» window (#2479): 90 days back by default. The operator narrows it by date rather than
    // paging an unbounded table (page-canon §6 date-window law). A payment older than the window is not
    // lost — it is outside the span you asked for, the same way Актуальне's past week is.
    public const int PaymentsWindowDays = 90;

    // #13873 — «Оплати» of one person, opened from their card: a year back, the span the teacher's card reads its last payment over. One person's rows are few, and a payment the card names must be there.
    public const int PayerPaymentsWindowDays = 365;
    public const int BothWaysWindowDays = 90;
    public const int OrdersWindowDays = 90;

    // «Клієнти» (#2540) — a year. Longer than the other cells on purpose: a relationship is not an event
    // that settles in a quarter, and «who joined this year» is a question a studio actually asks. The
    // window is what keeps the roster honest at the scale page-canon §6 names ("thousands of clients") —
    // it is a span, not a page counter. Older relationships are outside the span you asked for.
    public const int ClientsWindowDays = 365;

    // «Довіра» → «Історія актів» (#6948) — a year back, for «Клієнти»'s reason: the acts are a history, and a
    // span (not a page counter) is what keeps it honest. Older acts are outside the span asked for, not lost.
    public const int TrustHistoryWindowDays = 365;

    public const int ActualForwardDays = 7;

    // «Актуальне»'s loader is shared with the calendar, which asks it for ANY span — past months included —
    // and must keep every row. The feed's nearest-only rules (the series fold, the ended-row drop, the
    // reflection lookback) belong to the feed's window alone, and the loader can only recognise that window
    // by its start: «зараз» minus the in-progress lookback, within the seconds between FeedPage taking `now`
    // and the store reading its own clock.
    public static bool IsFeedWindow(DateTimeOffset from) =>
        Math.Abs((from + ActualInProgressLookback - DateTimeOffset.UtcNow).TotalSeconds) < 30;

    // A class that has STARTED but not finished is current, and «Актуальне» shows what is current. The sources
    // filter on StartUtc, so the window opens this far back and the store drops whatever has already ended
    // (DefaultActiveFeedStore.DropEnded). Twelve hours covers any single class or event day.
    public static readonly TimeSpan ActualInProgressLookback = TimeSpan.FromHours(12);

    public static (DateTimeOffset From, DateTimeOffset To) For(FeedGroup group, DateTimeOffset now)
    {
        // Актуальне is week ± per page-canon.md §6; the other cells are lenses with their own axis.
        // #6833 (owner ruling 2026-10-02): the NEAREST events only — what is running now and what is ahead.
        if (group.Id == FeedGroupPolicy.ActualId)
            return (now - ActualInProgressLookback, now.AddDays(ActualForwardDays));

        return group.Role switch
        {
            // «Оплати» (#2479) is a BACKWARD window: a payment is created and then settled, so its axis
            // runs into the past — pending above «зараз», the settled history below.
            FeedRole.Payments => (now.AddDays(-PaymentsWindowDays), now),
            // «Клієнти» (#2540) is BACKWARD-only, and strictly so: a relationship BEGAN — nobody joins in
            // the future, so a forward window would query a span in which no client can ever appear.
            FeedRole.Clients => (now.AddDays(-ClientsWindowDays), now),
            // «Історія актів» (#6948) is BACKWARD-only: an act has already happened. The default window below
            // is forward-looking and would have excluded every act the ledger holds.
            FeedRole.TrustHistory => (now.AddDays(-TrustHistoryWindowDays), now),
            // Both halves: «Заняття» (#2532) — scheduled ahead, looked back at; «Абонементи» (#2529) — a
            // membership RUNS OUT in the future.
            FeedRole.Slots or FeedRole.Memberships
                => (now.AddDays(-BothWaysWindowDays), now.AddDays(BothWaysWindowDays)),
            // Orders hold nothing but the past, so a forward window would query a range in which none can exist.
            FeedRole.Orders
                => (now.AddDays(-OrdersWindowDays), now),
            _ => (now, now.AddDays(90)),
        };
    }
}
