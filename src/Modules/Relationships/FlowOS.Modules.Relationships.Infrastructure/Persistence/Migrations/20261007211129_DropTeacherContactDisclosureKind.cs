// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropTeacherContactDisclosureKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "teacher_contact_disclosure_kind",
                schema: "relationships",
                table: "student_profiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "teacher_contact_disclosure_kind",
                schema: "relationships",
                table: "student_profiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
