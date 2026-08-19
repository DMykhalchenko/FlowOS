// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClearPreScopeAttemptLapseMarkers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #4000 — #3988's sweep shipped announcing EVERY subject, and ran that way until #3991 coupled
            // it to the prefixes that actually have a subscriber. In that window it stamped attempt_lapsed_at
            // on orders nobody listens for, and that stamp is a one-way door: LapseWithoutAttempt returns
            // early on a non-null marker, and both GetUnattemptedAsync's filter and the partial index
            // ix_orders_unattempted_created_at exclude the row from every future sweep. Nothing is broken
            // today — no booking-side subscriber exists — but the row is now invisible to the one that gets
            // added later, which is the failure that looks exactly like working correctly.
            //
            // Targeted at the STATE the marker is wrongly hiding, not at a subject shape and not at a
            // wall-clock cutoff. Subject shape is out because Payments must not learn what a subject ref
            // means (ADR-0004). A cutoff was the first attempt and is worse than it looks: staging is the
            // only stand that auto-deploys on merge, while prod and demo are promoted MANUALLY by digest
            // (flowos-ops deploy/flowos/README.md), so a stand that runs the #3988 digest does so strictly
            // AFTER any instant measured on staging — the one environment a staging-derived timestamp
            // cannot describe is the one it would need to. The same applies to a rollback: this migration
            // is recorded in __EFMigrationsHistory and never runs twice.
            //
            // So clear every marker on an order that is still otherwise sweepable — live, unsettled, not a
            // zero-amount tombstone. That set is exactly the rows the one-way door is holding shut, in any
            // environment, whenever this runs. A marker on a VOIDED or SETTLED order is left alone because
            // GetUnattemptedAsync excludes those rows anyway: clearing it would change nothing, and the
            // predicate below says so rather than relying on a downstream handler to be idempotent about
            // it. Nothing here can therefore cause a re-announcement of work already acted on.
            //
            // Measured on staging 2026-08-13: 8 orders, exactly 1 marker (a booking, stamped 19:24Z on the
            // first tick after #3988 deployed) and it matches this predicate. Clearing it announces nothing
            // today — "booking-" is not in the announced prefixes — it only restores the row to eligible if
            // a booking subscriber is ever added.
            migrationBuilder.Sql(
                """
                UPDATE payments.orders o
                SET attempt_lapsed_at = NULL
                WHERE o.attempt_lapsed_at IS NOT NULL
                  AND o.voided_at IS NULL
                  AND o.amount_due_kopecks > 0
                  AND NOT EXISTS (
                      SELECT 1 FROM payments.payments p
                      WHERE p.tenant_id = o.tenant_id AND p.order_id = o.id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deliberately not reversible. The marker's only content was the instant it was written, and
            // that instant is gone once cleared — restoring it would have to invent a timestamp, which
            // would re-close the one-way door on rows that are now correctly open.
        }
    }
}
