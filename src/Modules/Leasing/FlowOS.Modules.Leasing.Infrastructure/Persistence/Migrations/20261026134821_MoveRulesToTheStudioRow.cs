// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MoveRulesToTheStudioRow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-381 — the rules of renting live once, on the studio's row (hall_id IS NULL); a hall's row keeps its prices and whether it is for rent. Until now the
            // premises wizard wrote only hall rows, so a studio has no row of its own: it gets one, made from the hall that was offered FIRST (the earliest rentable_since,
            // then the earliest updated_at, then the id) — its rules and its prices. It is NOT for rent (is_rentable false): a studio row that were would turn on every hall
            // that has no row of its own, and the plan's quota counts rentable halls. A studio that already has its row is left alone.
            //
            // Where the hall rows of one studio disagree on a rule, the first hall's rule becomes the studio's and the others are no longer read: nothing is deleted — every
            // hall row keeps its old rule columns, so the choice can be redone from the data. The studios where this happens are counted before the release (the PR names the query).
            migrationBuilder.Sql(
                """
                INSERT INTO leasing.rental_terms
                    (id, tenant_id, hall_id, hour_price_kopecks, evening_price_kopecks, evening_from, evening_to_minutes, weekend_all_day_evening, confirmation,
                     free_cancel_hours, minimum_minutes, own_schedule_wins, free_for_actor_ids, rental_hours, is_rentable, rentable_since, updated_at)
                SELECT DISTINCT ON (t.tenant_id)
                    gen_random_uuid(), t.tenant_id, NULL, t.hour_price_kopecks, t.evening_price_kopecks, t.evening_from, t.evening_to_minutes, t.weekend_all_day_evening,
                    t.confirmation, t.free_cancel_hours, t.minimum_minutes, t.own_schedule_wins, t.free_for_actor_ids, t.rental_hours, false, NULL, now()
                FROM leasing.rental_terms t
                WHERE t.hall_id IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM leasing.rental_terms s WHERE s.tenant_id = t.tenant_id AND s.hall_id IS NULL)
                ORDER BY t.tenant_id, t.rentable_since NULLS LAST, t.updated_at, t.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo that is safe to undo: the studio rows this made cannot be told from one a host made afterwards, and the hall rows were never changed.
        }
    }
}
