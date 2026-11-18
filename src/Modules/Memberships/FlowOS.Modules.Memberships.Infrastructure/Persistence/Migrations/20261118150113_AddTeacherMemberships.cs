// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTeacherMemberships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "teacher_membership_plans",
                schema: "memberships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    visit_count = table.Column<int>(type: "integer", nullable: false),
                    is_unlimited = table.Column<bool>(type: "boolean", nullable: false),
                    validity_days = table.Column<int>(type: "integer", nullable: false),
                    price_kopecks = table.Column<long>(type: "bigint", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    scope = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_membership_plans", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "teacher_memberships",
                schema: "memberships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    remaining_visits = table.Column<int>(type: "integer", nullable: false),
                    is_unlimited = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    scope = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    status = table.Column<int>(type: "integer", nullable: false),
                    valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_memberships", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "teacher_membership_consumed_visits",
                schema: "memberships",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    attendance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_membership_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teacher_membership_consumed_visits", x => x.id);
                    table.ForeignKey(
                        name: "FK_teacher_membership_consumed_visits_teacher_memberships_teac~",
                        column: x => x.teacher_membership_id,
                        principalSchema: "memberships",
                        principalTable: "teacher_memberships",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_teacher_membership_consumed_visits_teacher_membership_id",
                schema: "memberships",
                table: "teacher_membership_consumed_visits",
                column: "teacher_membership_id");

            migrationBuilder.CreateIndex(
                name: "ux_teacher_membership_consumed_visits_attendance",
                schema: "memberships",
                table: "teacher_membership_consumed_visits",
                column: "attendance_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_teacher_membership_plans_actor_active",
                schema: "memberships",
                table: "teacher_membership_plans",
                columns: new[] { "actor_id", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_teacher_memberships_actor_student",
                schema: "memberships",
                table: "teacher_memberships",
                columns: new[] { "actor_id", "student_id" });

            migrationBuilder.CreateIndex(
                name: "ix_teacher_memberships_student",
                schema: "memberships",
                table: "teacher_memberships",
                column: "student_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "teacher_membership_consumed_visits",
                schema: "memberships");

            migrationBuilder.DropTable(
                name: "teacher_membership_plans",
                schema: "memberships");

            migrationBuilder.DropTable(
                name: "teacher_memberships",
                schema: "memberships");
        }
    }
}
