// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantCalendarSyncRecord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_calendar_sync_records",
                schema: "integrations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_integration_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    google_event_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_calendar_sync_records", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tenant_calendar_sync_records_tenant_id_session_id",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                columns: new[] { "tenant_id", "session_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tenant_calendar_sync_records_tenant_integration_id",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                column: "tenant_integration_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_calendar_sync_records",
                schema: "integrations");
        }
    }
}
