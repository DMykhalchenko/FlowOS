// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Booking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingReturnKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "return_key_expires_at_utc",
                schema: "booking",
                table: "bookings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "return_key_hash",
                schema: "booking",
                table: "bookings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "return_key_sealed_token",
                schema: "booking",
                table: "bookings",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "returned_at_utc",
                schema: "booking",
                table: "bookings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_bookings_return_key_hash",
                schema: "booking",
                table: "bookings",
                column: "return_key_hash",
                unique: true,
                filter: "return_key_hash IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_bookings_return_key_hash",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "return_key_expires_at_utc",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "return_key_hash",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "return_key_sealed_token",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "returned_at_utc",
                schema: "booking",
                table: "bookings");
        }
    }
}
