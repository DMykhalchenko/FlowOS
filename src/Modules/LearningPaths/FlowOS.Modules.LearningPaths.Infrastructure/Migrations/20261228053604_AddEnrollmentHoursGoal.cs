// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.LearningPaths.Infrastructure.Migrations;

/// <inheritdoc />
public partial class AddEnrollmentHoursGoal : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "hours_goal_minutes",
            schema: "learning_paths",
            table: "enrollments",
            type: "integer",
            nullable: true);

        // DEC-444 — existing enrolments take the snapshot their plan carries; no status is rewritten: one already Completed stays so.
        migrationBuilder.Sql("""
            UPDATE learning_paths.enrollments e
            SET hours_goal_minutes = p.hours_goal_minutes
            FROM learning_paths.learning_paths p
            WHERE p.id = e.learning_path_id AND p.hours_goal_minutes IS NOT NULL;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "hours_goal_minutes",
            schema: "learning_paths",
            table: "enrollments");
    }
}
