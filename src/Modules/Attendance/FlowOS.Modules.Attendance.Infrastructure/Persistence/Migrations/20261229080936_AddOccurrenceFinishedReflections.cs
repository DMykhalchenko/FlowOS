// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229080936_AddOccurrenceFinishedReflections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "occurrence_finished_reflections",
            schema: "attendance",
            columns: table => new
            {
                occurrence_id = table.Column<Guid>(type: "uuid", nullable: false),
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                subject = table.Column<Guid>(type: "uuid", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_occurrence_finished_reflections", x => new { x.occurrence_id, x.Id });
                table.ForeignKey(
                    name: "FK_occurrence_finished_reflections_act_occurrences_occurrence_~",
                    column: x => x.occurrence_id,
                    principalSchema: "attendance",
                    principalTable: "act_occurrences",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "uq_occurrence_finished_reflection_subject",
            schema: "attendance",
            table: "occurrence_finished_reflections",
            columns: new[] { "occurrence_id", "subject" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "occurrence_finished_reflections",
            schema: "attendance");
    }
}
