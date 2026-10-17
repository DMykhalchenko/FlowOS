// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRentableSince : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rentable_since",
                schema: "leasing",
                table: "rental_terms",
                type: "timestamp with time zone",
                nullable: true);

            // Terms that were already for rent keep a start: the plan quota (#7342) keeps the halls offered FIRST, and a row with no
            // «since» would sort before all of them. updated_at is the closest fact the table had.
            migrationBuilder.Sql(
                "UPDATE leasing.rental_terms SET rentable_since = updated_at WHERE is_rentable AND rentable_since IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "rentable_since",
                schema: "leasing",
                table: "rental_terms");
        }
    }
}
