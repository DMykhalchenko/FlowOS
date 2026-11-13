// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantAppCalendar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "google_calendar_id",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "flowos_calendar_id",
                schema: "integrations",
                table: "external_accounts",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "uses_app_calendar",
                schema: "integrations",
                table: "external_accounts",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "google_calendar_id",
                schema: "integrations",
                table: "tenant_calendar_sync_records");

            migrationBuilder.DropColumn(
                name: "flowos_calendar_id",
                schema: "integrations",
                table: "external_accounts");

            migrationBuilder.DropColumn(
                name: "uses_app_calendar",
                schema: "integrations",
                table: "external_accounts");
        }
    }
}
