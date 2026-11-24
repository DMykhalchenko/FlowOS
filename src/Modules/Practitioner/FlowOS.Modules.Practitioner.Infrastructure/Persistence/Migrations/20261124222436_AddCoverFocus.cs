// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCoverFocus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "cover_focus_x",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "double precision",
                nullable: false,
                defaultValue: 0.5);

            migrationBuilder.AddColumn<double>(
                name: "cover_focus_y",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "double precision",
                nullable: false,
                defaultValue: 0.5);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cover_focus_x",
                schema: "practitioner",
                table: "practitioner_profiles");

            migrationBuilder.DropColumn(
                name: "cover_focus_y",
                schema: "practitioner",
                table: "practitioner_profiles");
        }
    }
}
