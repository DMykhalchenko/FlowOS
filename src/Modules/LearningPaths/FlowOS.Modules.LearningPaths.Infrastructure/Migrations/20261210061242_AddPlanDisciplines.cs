// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.LearningPaths.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanDisciplines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "discipline_key",
                schema: "learning_paths",
                table: "learning_paths",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "second_discipline_key",
                schema: "learning_paths",
                table: "learning_paths",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "discipline_key",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropColumn(
                name: "second_discipline_key",
                schema: "learning_paths",
                table: "learning_paths");
        }
    }
}
