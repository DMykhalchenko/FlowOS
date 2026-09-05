// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Booking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingSubjectAndNullableTenant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_bookings_active_client_slot",
                schema: "booking",
                table: "bookings");

            migrationBuilder.RenameColumn(
                name: "client_id",
                schema: "booking",
                table: "bookings",
                newName: "subject_id");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "booking",
                table: "bookings",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            // Every row that exists before this migration was created through Create(), the
            // tenant-scoped path — never CreateForVenuelessEvent() (#5158, not merged until this
            // change) — so "Client" is not a guessed default, it is the only value any pre-existing
            // row's subject could ever have been.
            migrationBuilder.AddColumn<string>(
                name: "subject_kind",
                schema: "booking",
                table: "bookings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Client");

            migrationBuilder.CreateIndex(
                name: "ux_bookings_active_actor_slot",
                schema: "booking",
                table: "bookings",
                columns: new[] { "subject_id", "slot_id" },
                unique: true,
                filter: "status <> 2 AND tenant_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_bookings_active_client_slot",
                schema: "booking",
                table: "bookings",
                columns: new[] { "tenant_id", "subject_id", "slot_id" },
                unique: true,
                filter: "status <> 2 AND tenant_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_bookings_active_actor_slot",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "ux_bookings_active_client_slot",
                schema: "booking",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "subject_kind",
                schema: "booking",
                table: "bookings");

            migrationBuilder.RenameColumn(
                name: "subject_id",
                schema: "booking",
                table: "bookings",
                newName: "client_id");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "booking",
                table: "bookings",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_bookings_active_client_slot",
                schema: "booking",
                table: "bookings",
                columns: new[] { "tenant_id", "client_id", "slot_id" },
                unique: true,
                filter: "status <> 2");
        }
    }
}
