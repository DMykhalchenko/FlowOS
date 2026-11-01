// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudioInstructorArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_anonymised",
                schema: "scheduling",
                table: "studio_instructors",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "scheduling",
                table: "studio_instructors",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "phone",
                schema: "scheduling",
                table: "studio_instructors",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_anonymised",
                schema: "scheduling",
                table: "studio_instructors");

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "scheduling",
                table: "studio_instructors");

            migrationBuilder.DropColumn(
                name: "phone",
                schema: "scheduling",
                table: "studio_instructors");
        }
    }
}
