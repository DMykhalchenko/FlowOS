// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Booking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWaitlistPromotedForBookingId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "promoted_for_booking_id",
                schema: "booking",
                table: "waitlist_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_waitlist_entries_promoted_for_booking",
                schema: "booking",
                table: "waitlist_entries",
                columns: new[] { "tenant_id", "promoted_for_booking_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_waitlist_entries_promoted_for_booking",
                schema: "booking",
                table: "waitlist_entries");

            migrationBuilder.DropColumn(
                name: "promoted_for_booking_id",
                schema: "booking",
                table: "waitlist_entries");
        }
    }
}
