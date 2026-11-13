// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduleSlotMinBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "min_bookings_count",
                schema: "scheduling",
                table: "schedule_slots",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "min_bookings_hours_before",
                schema: "scheduling",
                table: "schedule_slots",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "min_bookings_count",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "min_bookings_hours_before",
                schema: "scheduling",
                table: "schedule_slots");
        }
    }
}
