// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Booking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWaitlistJoinUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ux_waitlist_entries_queued_client_slot",
                schema: "booking",
                table: "waitlist_entries",
                columns: new[] { "tenant_id", "slot_id", "client_id" },
                unique: true,
                filter: "status = 0");

            migrationBuilder.CreateIndex(
                name: "ux_waitlist_entries_slot_position",
                schema: "booking",
                table: "waitlist_entries",
                columns: new[] { "tenant_id", "slot_id", "position" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_waitlist_entries_queued_client_slot",
                schema: "booking",
                table: "waitlist_entries");

            migrationBuilder.DropIndex(
                name: "ux_waitlist_entries_slot_position",
                schema: "booking",
                table: "waitlist_entries");
        }
    }
}
