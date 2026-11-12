// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerAppCalendar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "flowos_calendar_id",
                schema: "practitioner",
                table: "practitioner_integrations",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "uses_app_calendar",
                schema: "practitioner",
                table: "practitioner_integrations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "google_calendar_id",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "flowos_calendar_id",
                schema: "practitioner",
                table: "practitioner_integrations");

            migrationBuilder.DropColumn(
                name: "uses_app_calendar",
                schema: "practitioner",
                table: "practitioner_integrations");

            migrationBuilder.DropColumn(
                name: "google_calendar_id",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records");
        }
    }
}
