// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RetireStudentTeacherEdge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #2191 — converge the student→teacher follow leg onto FollowEdge before dropping its table.
            // Each existing student_teacher_edge (student→teacher) becomes a follow_edge (follower=student,
            // followed=teacher). ON CONFLICT DO NOTHING skips pairs the generalized profile-page follow
            // toggle already created, so a student who followed a teacher via both paths keeps one edge.
            migrationBuilder.Sql(
                """
                INSERT INTO relationships.follow_edges (id, follower_actor_id, followed_actor_id, established_at)
                SELECT gen_random_uuid(), student_actor_id, teacher_actor_id, established_at
                FROM relationships.student_teacher_edges
                ON CONFLICT (follower_actor_id, followed_actor_id) DO NOTHING;
                """);

            migrationBuilder.DropTable(
                name: "student_teacher_edges",
                schema: "relationships");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Structural rollback only — the Up backfill is NOT inverted. This convergence is one-way:
            // once student→teacher rows are merged into follow_edges they are indistinguishable from
            // follows created on any other surface, so there is no correct way to re-extract just the
            // teacher-follows back into student_teacher_edges. The data is not lost (it lives on in
            // follow_edges, and a re-applied Up re-backfills idempotently), but a rolled-back build that
            // reads student_teacher_edges will see it empty. Recreate the table so the schema reverts.
            migrationBuilder.CreateTable(
                name: "student_teacher_edges",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    established_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    student_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_actor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_student_teacher_edges", x => x.id);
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
        }
    }
}
