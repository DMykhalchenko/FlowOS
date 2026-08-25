// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerCalendarSyncRecordAndBusyBlock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "practitioner_calendar_busy_blocks",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    practitioner_integration_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    detected_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_practitioner_calendar_busy_blocks", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "practitioner_calendar_sync_records",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    practitioner_integration_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_practitioner_calendar_sync_records", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_practitioner_calendar_busy_blocks_integration_start_end",
                schema: "practitioner",
                table: "practitioner_calendar_busy_blocks",
                columns: new[] { "practitioner_integration_id", "start_utc", "end_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_practitioner_calendar_sync_records_integration_tenant_session",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records",
                columns: new[] { "practitioner_integration_id", "tenant_id", "session_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "practitioner_calendar_busy_blocks",
                schema: "practitioner");

            migrationBuilder.DropTable(
                name: "practitioner_calendar_sync_records",
                schema: "practitioner");
        }
    }
}
