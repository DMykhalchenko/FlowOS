// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    // ADR-0029 / #8795 — SlotAvailabilityGuard reads the overlapping slots and then writes, so two concurrent creates both pass it. These
    // constraints are the floor: per tenant, one hall (or one instructor) cannot hold two non-cancelled slots whose windows overlap.
    //  - WHERE status <> 2: Cancelled (persisted by ordinal) never blocks anyone, as in the guard.
    //  - a NULL hall / instructor / tenant never equals itself, so an online class, an instructor-less class and a venue-less slot
    //    (#4952) conflict on nothing here — the rule the guard has had since #6978.
    //  - tstzrange is half-open [start, end): a class that ends when the next begins does not overlap, as in TimeRange.Overlaps.
    // EF has no model for an exclusion constraint, so they live here as SQL and not in the snapshot.
    /// <inheritdoc />
    public partial class SlotNoOverlapExclusion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.Sql(
                """
                ALTER TABLE scheduling.schedule_slots
                    ADD CONSTRAINT ex_schedule_slots_hall_no_overlap
                    EXCLUDE USING gist (tenant_id WITH =, hall_id WITH =, tstzrange(start_utc, end_utc) WITH &&)
                    WHERE (status <> 2);
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE scheduling.schedule_slots
                    ADD CONSTRAINT ex_schedule_slots_instructor_no_overlap
                    EXCLUDE USING gist (tenant_id WITH =, instructor_id WITH =, tstzrange(start_utc, end_utc) WITH &&)
                    WHERE (status <> 2);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE scheduling.schedule_slots DROP CONSTRAINT ex_schedule_slots_instructor_no_overlap;");
            migrationBuilder.Sql("ALTER TABLE scheduling.schedule_slots DROP CONSTRAINT ex_schedule_slots_hall_no_overlap;");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:btree_gist", ",,");
        }
    }
}
