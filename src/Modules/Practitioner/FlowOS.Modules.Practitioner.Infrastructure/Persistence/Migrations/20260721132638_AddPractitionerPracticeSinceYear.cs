// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerPracticeSinceYear : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "practice_since_year",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "practice_since_year",
                schema: "practitioner",
                table: "practitioner_profiles");
        }
    }
}
