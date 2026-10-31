// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEdgeContactDisclosureOverride : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "email_disclosure_override",
                schema: "relationships",
                table: "teacher_student_edges",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "phone_disclosure_override",
                schema: "relationships",
                table: "teacher_student_edges",
                type: "boolean",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "email_disclosure_override",
                schema: "relationships",
                table: "teacher_student_edges");

            migrationBuilder.DropColumn(
                name: "phone_disclosure_override",
                schema: "relationships",
                table: "teacher_student_edges");
        }
    }
}
