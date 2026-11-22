// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentContactSharingWithSpaces : Migration
    {
        /// <inheritdoc />
        // D52-V1 (#11042): a space already read the phone from its record (DEC-032), so an existing profile starts with the phone ON for spaces and nothing is taken away; no space ever read an
        // e-mail, so the e-mail starts OFF. A new profile gets both on from StudentProfile.Provision.
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "share_contact_email_with_spaces",
                schema: "relationships",
                table: "student_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "share_contact_phone_with_spaces",
                schema: "relationships",
                table: "student_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "share_contact_email_with_spaces",
                schema: "relationships",
                table: "student_profiles");

            migrationBuilder.DropColumn(
                name: "share_contact_phone_with_spaces",
                schema: "relationships",
                table: "student_profiles");
        }
    }
}
