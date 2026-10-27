// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRentalMinimum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "minimum_minutes",
                schema: "leasing",
                table: "rental_terms",
                type: "integer",
                nullable: false,
                // A row from before the setting refuses exactly what it refused: one step of 30 minutes (DEC-284 D28-E2). The 60 the form offers is a pre-fill
                // for a hall with no terms yet, never applied to a row that exists.
                defaultValue: 30);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "minimum_minutes",
                schema: "leasing",
                table: "rental_terms");
        }
    }
}
