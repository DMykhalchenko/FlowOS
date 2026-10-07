// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDefaultClassFormatAndMeetingLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "default_class_format",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "default_meeting_link",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "default_class_format",
                schema: "practitioner",
                table: "practitioner_profiles");

            migrationBuilder.DropColumn(
                name: "default_meeting_link",
                schema: "practitioner",
                table: "practitioner_profiles");
        }
    }
}
