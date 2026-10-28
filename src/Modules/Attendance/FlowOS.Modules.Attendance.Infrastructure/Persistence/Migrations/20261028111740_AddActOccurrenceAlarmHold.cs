// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActOccurrenceAlarmHold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "alarm_held_since_utc",
                schema: "attendance",
                table: "act_occurrences",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "alarm_held_total",
                schema: "attendance",
                table: "act_occurrences",
                type: "interval",
                nullable: false,
                defaultValue: new TimeSpan(0, 0, 0, 0, 0));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "alarm_last_released_at_utc",
                schema: "attendance",
                table: "act_occurrences",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "alarm_held_since_utc",
                schema: "attendance",
                table: "act_occurrences");

            migrationBuilder.DropColumn(
                name: "alarm_held_total",
                schema: "attendance",
                table: "act_occurrences");

            migrationBuilder.DropColumn(
                name: "alarm_last_released_at_utc",
                schema: "attendance",
                table: "act_occurrences");
        }
    }
}
