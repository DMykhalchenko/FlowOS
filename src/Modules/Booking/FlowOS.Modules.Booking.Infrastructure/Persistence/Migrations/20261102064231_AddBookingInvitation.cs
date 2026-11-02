// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Booking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingInvitation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "invite_expires_at_utc",
                schema: "booking",
                table: "bookings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "invited_by_actor_id",
                schema: "booking",
                table: "bookings",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_bookings_open_invitations_due",
                schema: "booking",
                table: "bookings",
                column: "invite_expires_at_utc",
                filter: "invited_by_actor_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_bookings_open_invitations_due",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "invite_expires_at_utc",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "invited_by_actor_id",
                schema: "booking",
                table: "bookings");
        }
    }
}
