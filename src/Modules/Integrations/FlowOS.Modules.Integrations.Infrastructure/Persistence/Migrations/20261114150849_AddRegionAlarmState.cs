// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRegionAlarmState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "alarm_signal_inbox",
                schema: "integrations",
                columns: table => new
                {
                    source_event_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    received_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alarm_signal_inbox", x => x.source_event_id);
                });

            migrationBuilder.CreateTable(
                name: "region_alarm_states",
                schema: "integrations",
                columns: table => new
                {
                    provider = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    region_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    level = table.Column<int>(type: "integer", nullable: false),
                    observed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                    // The scaffolded `xmin = table.Column<uint>(type: "xid", rowVersion: true …)` line was REMOVED: xmin is PostgreSQL's own SYSTEM
                    // column, present on every table, and listing it fails with "column name 'xmin' conflicts with a system column name". The model
                    // still maps the row version to it (ADR-0029; same precedent as AddCollaborationRecommendations).
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_region_alarm_states", x => new { x.provider, x.region_id });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alarm_signal_inbox",
                schema: "integrations");

            migrationBuilder.DropTable(
                name: "region_alarm_states",
                schema: "integrations");
        }
    }
}
