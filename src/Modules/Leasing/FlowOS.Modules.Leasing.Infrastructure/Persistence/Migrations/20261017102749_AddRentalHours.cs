// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRentalHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "rental_hours",
                schema: "leasing",
                table: "rental_terms",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: ";;;;;;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "rental_hours",
                schema: "leasing",
                table: "rental_terms");
        }
    }
}
