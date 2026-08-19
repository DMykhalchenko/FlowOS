// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RelationshipEdgeGraph_TeacherStudent_StudentTeacher : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "student_teacher_edges",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    established_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_student_teacher_edges", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "teacher_student_edges",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_trusted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    established_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_student_edges", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_student_teacher_edges_teacher",
                schema: "relationships",
                table: "student_teacher_edges",
                column: "teacher_actor_id");

            migrationBuilder.CreateIndex(
                name: "uq_student_teacher_edges_pair",
                schema: "relationships",
                table: "student_teacher_edges",
                columns: new[] { "student_actor_id", "teacher_actor_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_teacher_student_edges_student",
                schema: "relationships",
                table: "teacher_student_edges",
                column: "student_actor_id");

            migrationBuilder.CreateIndex(
                name: "uq_teacher_student_edges_pair",
                schema: "relationships",
                table: "teacher_student_edges",
                columns: new[] { "teacher_actor_id", "student_actor_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "student_teacher_edges",
                schema: "relationships");

            migrationBuilder.DropTable(
                name: "teacher_student_edges",
                schema: "relationships");
        }
    }
}
