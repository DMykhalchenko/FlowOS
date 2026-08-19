// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRecurringScheduleDiscipline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "discipline",
                schema: "scheduling",
                table: "recurring_schedules",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            // A series with no discipline would materialise slots the aggregate now refuses to build
            // (schedule.discipline_required), so the default "" above is not a resting state — it is a
            // landmine. A recurring schedule is a TEMPLATE, not a commitment: nobody booked it, so
            // removing it destroys no promise. The occurrences it already materialised are ordinary
            // slots and are handled separately below.
            migrationBuilder.Sql("""
                DELETE FROM scheduling.recurring_schedules WHERE discipline = '';
                """);

            // Untagged slots: invisible to every student since the discovery filter landed (#2500), and
            // now impossible to create. Owner's call (2026-07-11) is to delete the invalid data — the
            // project is pre-release, so there is no production data to weigh.
            //
            // The booking guard is NOT caution about that: deleting a slot someone booked would leave the
            // booking row pointing at a slot that no longer exists, and a Scheduling migration must not
            // reach into booking.* to clean up after itself — that would put a cross-module dependency
            // into the schema. So we delete only the untagged slots nobody joined; anything with a booking
            // is left intact and visible rather than half-removed. (All 73 untagged slots on the demo data
            // had zero bookings, so this drops nothing there today.)
            // The booking table may not exist yet: on a FRESH database every module's migrations run in
            // sequence, and Scheduling's run before Booking's — so a bare reference to booking.bookings
            // aborts the whole migration with 42P01 and the app never starts. (That is not hypothetical:
            // it is exactly how this was found, on the first fresh database after the change merged.)
            // Where the table is absent there are no bookings either — and no slots at all — so the
            // unguarded delete is both safe and a no-op.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('booking.bookings') IS NOT NULL THEN
                        DELETE FROM scheduling.schedule_slots s
                        WHERE (s.discipline IS NULL OR s.discipline = '')
                          AND NOT EXISTS (SELECT 1 FROM booking.bookings b WHERE b.slot_id = s.id);
                    ELSE
                        DELETE FROM scheduling.schedule_slots s
                        WHERE (s.discipline IS NULL OR s.discipline = '');
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "discipline",
                schema: "scheduling",
                table: "recurring_schedules");
        }
    }
}
