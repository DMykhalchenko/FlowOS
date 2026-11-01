// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropStudentDisclosedContactCopy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-391: the stored copy retires. The CHOICE already lives in share_contact_phone / share_contact_email (AddStudentContactSharing,
            // backfilled from these very columns), and the value shown to a teacher is the account's own — so nothing here is read any more.
            migrationBuilder.DropColumn(
                name: "disclosed_teacher_email",
                schema: "relationships",
                table: "student_profiles");

            migrationBuilder.DropColumn(
                name: "disclosed_teacher_phone",
                schema: "relationships",
                table: "student_profiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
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
        }
    }
}
