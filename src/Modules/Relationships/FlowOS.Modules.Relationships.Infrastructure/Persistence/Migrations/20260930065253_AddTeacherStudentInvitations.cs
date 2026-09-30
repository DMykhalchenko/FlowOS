// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTeacherStudentInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "teacher_student_invitations",
                schema: "relationships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    invitee_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    contact = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    accepted_by_actor_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_student_invitations", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_teacher_student_invitations_teacher_status",
                schema: "relationships",
                table: "teacher_student_invitations",
                columns: new[] { "teacher_actor_id", "status" });

            migrationBuilder.CreateIndex(
                name: "uq_teacher_student_invitations_token",
                schema: "relationships",
                table: "teacher_student_invitations",
                column: "token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "teacher_student_invitations",
                schema: "relationships");
        }
    }
}
