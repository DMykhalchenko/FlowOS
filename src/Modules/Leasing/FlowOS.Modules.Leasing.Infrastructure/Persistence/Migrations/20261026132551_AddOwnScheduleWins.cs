// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOwnScheduleWins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "own_schedule_wins",
                schema: "leasing",
                table: "rental_terms",
                type: "boolean",
                nullable: false,
                // A row from before the setting behaves as it always did: the studio's own class may be scheduled over a rented window (D16-R6, DEC-380).
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "own_schedule_wins",
                schema: "leasing",
                table: "rental_terms");
        }
    }
}
