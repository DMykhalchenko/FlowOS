// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleSlotEventType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "event_type",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Class");

            // #3330 — a slot already grouped into a recurrence is a series; the aggregate's own guard
            // (ScheduleSlot.EnsureEventTypeAgreesWithRecurrence) would refuse the default "Class" value
            // on any row that carries a recurrence_group_id, so existing series rows must be backfilled
            // explicitly rather than left at the column default. A pre-#3304 Masterclass cannot be told
            // apart from an ordinary Class after the fact — that distinction was never persisted — so
            // those rows read as Class from here on; that is the honest limit of a column added today.
            migrationBuilder.Sql(
                "UPDATE scheduling.schedule_slots SET event_type = 'Series' WHERE recurrence_group_id IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "event_type",
                schema: "scheduling",
                table: "schedule_slots");
        }
    }
}
