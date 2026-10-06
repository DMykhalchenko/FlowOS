// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleSlotOnlineFormat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "format",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "InPerson");

            migrationBuilder.AddColumn<string>(
                name: "meeting_link",
                schema: "scheduling",
                table: "schedule_slots",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_schedule_slots_online_link",
                schema: "scheduling",
                table: "schedule_slots",
                sql: "(format = 'Online') = (meeting_link IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_schedule_slots_online_no_hall",
                schema: "scheduling",
                table: "schedule_slots",
                sql: "format <> 'Online' OR hall_id IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_schedule_slots_online_link",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropCheckConstraint(
                name: "ck_schedule_slots_online_no_hall",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "format",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "meeting_link",
                schema: "scheduling",
                table: "schedule_slots");
        }
    }
}
