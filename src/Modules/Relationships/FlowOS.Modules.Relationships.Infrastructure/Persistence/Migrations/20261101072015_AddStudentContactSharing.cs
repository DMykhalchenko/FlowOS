// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentContactSharing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "share_contact_email",
                schema: "relationships",
                table: "student_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "share_contact_phone",
                schema: "relationships",
                table: "student_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // DEC-391 (owner, «зберегти як є»): an account that had disclosed a channel keeps it on; a channel with no stored
            // copy stays off. Nobody is disclosed anything they did not open. A profile created from now on is on (the aggregate).
            migrationBuilder.Sql(@"UPDATE relationships.student_profiles
                SET share_contact_phone = disclosed_teacher_phone IS NOT NULL,
                    share_contact_email = disclosed_teacher_email IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "share_contact_email",
                schema: "relationships",
                table: "student_profiles");

            migrationBuilder.DropColumn(
                name: "share_contact_phone",
                schema: "relationships",
                table: "student_profiles");
        }
    }
}
