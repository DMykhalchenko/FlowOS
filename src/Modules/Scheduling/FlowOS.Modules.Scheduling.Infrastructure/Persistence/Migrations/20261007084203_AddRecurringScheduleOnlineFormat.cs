// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRecurringScheduleOnlineFormat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "hall_id",
                schema: "scheduling",
                table: "recurring_schedules",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "format",
                schema: "scheduling",
                table: "recurring_schedules",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "InPerson");

            migrationBuilder.AddColumn<string>(
                name: "meeting_link",
                schema: "scheduling",
                table: "recurring_schedules",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_recurring_schedules_online_hall",
                schema: "scheduling",
                table: "recurring_schedules",
                sql: "(format = 'Online') = (hall_id IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recurring_schedules_online_link",
                schema: "scheduling",
                table: "recurring_schedules",
                sql: "(format = 'Online') = (meeting_link IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Online templates have no hall, and hall_id goes back to NOT NULL below, so they cannot survive the
            // rollback — delete them first rather than let the AlterColumn fail on the first one (#7111).
            migrationBuilder.Sql("DELETE FROM scheduling.recurring_schedules WHERE hall_id IS NULL;");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recurring_schedules_online_hall",
                schema: "scheduling",
                table: "recurring_schedules");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recurring_schedules_online_link",
                schema: "scheduling",
                table: "recurring_schedules");

            migrationBuilder.DropColumn(
                name: "format",
                schema: "scheduling",
                table: "recurring_schedules");

            migrationBuilder.DropColumn(
                name: "meeting_link",
                schema: "scheduling",
                table: "recurring_schedules");

            migrationBuilder.AlterColumn<Guid>(
                name: "hall_id",
                schema: "scheduling",
                table: "recurring_schedules",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
