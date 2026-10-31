// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Booking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingPersonalLinkHash : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "personal_link_hash",
                schema: "booking",
                table: "bookings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_bookings_personal_link_hash",
                schema: "booking",
                table: "bookings",
                column: "personal_link_hash",
                unique: true,
                filter: "personal_link_hash IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_bookings_personal_link_hash",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "personal_link_hash",
                schema: "booking",
                table: "bookings");
        }
    }
}
