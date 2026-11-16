// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.LearningPaths.Infrastructure.Migrations
{
    // `xmin` is the PostgreSQL SYSTEM column every table already has: LearningPath's row version (ADR-0029) is mapped onto it, not created, so the
    // scaffolded AddColumn/DropColumn for it are removed — they would target a reserved name and fail. The snapshot still records it.
    // `levels` gets an empty-array default so the plans that exist today read as «no levels».
    /// <inheritdoc />
    public partial class AddPathForm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_enrolled_at",
                schema: "learning_paths",
                table: "learning_paths",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "form",
                schema: "learning_paths",
                table: "learning_paths",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Steps");

            migrationBuilder.AddColumn<int>(
                name: "hours_goal_minutes",
                schema: "learning_paths",
                table: "learning_paths",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "levels",
                schema: "learning_paths",
                table: "learning_paths",
                type: "text[]",
                nullable: false,
                defaultValueSql: "ARRAY[]::text[]");


            migrationBuilder.AddColumn<string>(
                name: "form",
                schema: "learning_paths",
                table: "enrollments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Steps");

            migrationBuilder.AddColumn<int>(
                name: "level_count",
                schema: "learning_paths",
                table: "enrollments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "level_index",
                schema: "learning_paths",
                table: "enrollments",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "enrollment_hours",
                schema: "learning_paths",
                columns: table => new
                {
                    occurrence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enrollment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_enrollment_hours", x => new { x.enrollment_id, x.occurrence_id });
                    table.ForeignKey(
                        name: "FK_enrollment_hours_enrollments_enrollment_id",
                        column: x => x.enrollment_id,
                        principalSchema: "learning_paths",
                        principalTable: "enrollments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "enrollment_hours",
                schema: "learning_paths");

            migrationBuilder.DropColumn(
                name: "first_enrolled_at",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropColumn(
                name: "form",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropColumn(
                name: "hours_goal_minutes",
                schema: "learning_paths",
                table: "learning_paths");

            migrationBuilder.DropColumn(
                name: "levels",
                schema: "learning_paths",
                table: "learning_paths");


            migrationBuilder.DropColumn(
                name: "form",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropColumn(
                name: "level_count",
                schema: "learning_paths",
                table: "enrollments");

            migrationBuilder.DropColumn(
                name: "level_index",
                schema: "learning_paths",
                table: "enrollments");
        }
    }
}
