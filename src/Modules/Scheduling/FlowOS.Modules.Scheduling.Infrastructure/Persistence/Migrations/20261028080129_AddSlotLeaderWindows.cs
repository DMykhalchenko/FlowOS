// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    // DEC-384 item 3 / #7345 (owner 2026-10-28) — a person is committed for the window of THEIR part, so the instructor exclusion moves from the slot (its whole time,
    // held by part 0's leader only) to one row per led part. The slot-level instructor constraint of ADR-0029 / #8795 is dropped here: two variants of the rule must not
    // coexist. A cancelled class, a class with no studio (#4952), no leader or no time yet has no row — it conflicts with nobody, as before.
    public partial class AddSlotLeaderWindows : Migration
    {
        // The rows of every slot that exists, in the shape SchedulingDbContext.LeaderWindowsOf writes them: a class with no stored parts is ONE row over its whole time;
        // a class with parts is one row per led part, the part's window being the start plus the minutes of the parts before it (SlotPart serialises as {Order, Discipline,
        // LeaderId:{Value}|null, Minutes}). Public so a test can run it against the same slots the projection wrote and compare.
        public const string BackfillSql =
            """
            INSERT INTO scheduling.slot_leader_windows (slot_id, part_order, tenant_id, instructor_id, start_utc, end_utc)
            SELECT s.id, 0, s.tenant_id, s.instructor_id, s.start_utc, s.end_utc
            FROM scheduling.schedule_slots s
            WHERE s.status <> 2 AND s.tenant_id IS NOT NULL AND s.instructor_id IS NOT NULL AND s.start_utc IS NOT NULL
              AND jsonb_array_length(s.parts) = 0;

            INSERT INTO scheduling.slot_leader_windows (slot_id, part_order, tenant_id, instructor_id, start_utc, end_utc)
            SELECT s.id, p.part_order, s.tenant_id, p.leader, s.start_utc + p.minutes_before * interval '1 minute',
                   s.start_utc + (p.minutes_before + p.minutes) * interval '1 minute'
            FROM scheduling.schedule_slots s
            CROSS JOIN LATERAL (
                SELECT (e.value ->> 'Order')::int AS part_order,
                       (e.value -> 'LeaderId' ->> 'Value')::uuid AS leader,
                       (e.value ->> 'Minutes')::int AS minutes,
                       COALESCE(SUM((e.value ->> 'Minutes')::int) OVER (ORDER BY (e.value ->> 'Order')::int
                                ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING), 0) AS minutes_before
                FROM jsonb_array_elements(s.parts) AS e
            ) p
            WHERE s.status <> 2 AND s.tenant_id IS NOT NULL AND s.start_utc IS NOT NULL AND jsonb_array_length(s.parts) > 0 AND p.leader IS NOT NULL;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "slot_leader_windows",
                schema: "scheduling",
                columns: table => new
                {
                    slot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_order = table.Column<int>(type: "integer", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instructor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_slot_leader_windows", x => new { x.slot_id, x.part_order });
                });

            migrationBuilder.CreateIndex(
                name: "ix_slot_leader_windows_tenant_instructor",
                schema: "scheduling",
                table: "slot_leader_windows",
                columns: new[] { "tenant_id", "instructor_id" });

            migrationBuilder.Sql(BackfillSql);

            // EF has no model for an exclusion constraint, so it lives here as SQL, like the hall one. tstzrange is half-open: a part that ends when the next begins
            // does not overlap. Rows exist only for non-cancelled classes, so no status filter is needed.
            migrationBuilder.Sql(
                """
                ALTER TABLE scheduling.slot_leader_windows
                    ADD CONSTRAINT ex_slot_leader_windows_no_overlap
                    EXCLUDE USING gist (tenant_id WITH =, instructor_id WITH =, tstzrange(start_utc, end_utc) WITH &&);
                """);

            migrationBuilder.Sql("ALTER TABLE scheduling.schedule_slots DROP CONSTRAINT ex_schedule_slots_instructor_no_overlap;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE scheduling.schedule_slots
                    ADD CONSTRAINT ex_schedule_slots_instructor_no_overlap
                    EXCLUDE USING gist (tenant_id WITH =, instructor_id WITH =, tstzrange(start_utc, end_utc) WITH &&)
                    WHERE (status <> 2);
                """);

            migrationBuilder.DropTable(
                name: "slot_leader_windows",
                schema: "scheduling");
        }
    }
}
