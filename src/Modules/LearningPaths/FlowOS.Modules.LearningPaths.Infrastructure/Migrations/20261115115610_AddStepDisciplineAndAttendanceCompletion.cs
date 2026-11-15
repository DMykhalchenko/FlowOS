// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.LearningPaths.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStepDisciplineAndAttendanceCompletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "discipline_key",
                schema: "learning_paths",
                table: "learning_path_steps",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "completed_by_occurrence_id",
                schema: "learning_paths",
                table: "enrollment_step_progress",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "discipline_key",
                schema: "learning_paths",
                table: "learning_path_steps");

            migrationBuilder.DropColumn(
                name: "completed_by_occurrence_id",
                schema: "learning_paths",
                table: "enrollment_step_progress");
        }
    }
}
