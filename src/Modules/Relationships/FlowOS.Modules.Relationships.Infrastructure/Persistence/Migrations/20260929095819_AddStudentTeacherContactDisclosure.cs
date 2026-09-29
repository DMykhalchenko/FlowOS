// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentTeacherContactDisclosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "disclosed_teacher_email",
                schema: "relationships",
                table: "student_profiles",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "disclosed_teacher_phone",
                schema: "relationships",
                table: "student_profiles",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "teacher_contact_disclosure_kind",
                schema: "relationships",
                table: "student_profiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "disclosed_teacher_email",
                schema: "relationships",
                table: "student_profiles");

            migrationBuilder.DropColumn(
                name: "disclosed_teacher_phone",
                schema: "relationships",
                table: "student_profiles");

            migrationBuilder.DropColumn(
                name: "teacher_contact_disclosure_kind",
                schema: "relationships",
                table: "student_profiles");
        }
    }
}
