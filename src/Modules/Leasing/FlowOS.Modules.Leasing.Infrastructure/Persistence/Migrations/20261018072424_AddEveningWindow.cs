// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEveningWindow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "evening_to_minutes",
                schema: "leasing",
                table: "rental_terms",
                type: "integer",
                nullable: false,
                // The old rule charged the evening rate from EveningFrom to midnight, so an existing row keeps its price only
                // if its window ends at 24:00 — not at the 22:00 a new row is offered (DEC-284 D28-E1).
                defaultValue: 1440);

            migrationBuilder.AddColumn<bool>(
                name: "weekend_all_day_evening",
                schema: "leasing",
                table: "rental_terms",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "evening_to_minutes",
                schema: "leasing",
                table: "rental_terms");

            migrationBuilder.DropColumn(
                name: "weekend_all_day_evening",
                schema: "leasing",
                table: "rental_terms");
        }
    }
}
