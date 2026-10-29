// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Booking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWaitlistSubject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Every waiting person before this migration was a studio's client (an actor could not queue), so "Client" is the only
            // value any existing row's subject could have had — not a guessed default. The queue's indexes follow the renamed column.
            migrationBuilder.RenameColumn(
                name: "client_id",
                schema: "booking",
                table: "waitlist_entries",
                newName: "subject_id");

            migrationBuilder.AddColumn<string>(
                name: "subject_kind",
                schema: "booking",
                table: "waitlist_entries",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Client");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "subject_kind",
                schema: "booking",
                table: "waitlist_entries");

            migrationBuilder.RenameColumn(
                name: "subject_id",
                schema: "booking",
                table: "waitlist_entries",
                newName: "client_id");
        }
    }
}
