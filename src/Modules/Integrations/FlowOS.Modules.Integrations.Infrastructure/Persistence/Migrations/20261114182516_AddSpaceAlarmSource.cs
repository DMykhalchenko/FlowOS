// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpaceAlarmSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "space_alarm_sources",
                schema: "integrations",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mode = table.Column<int>(type: "integer", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                    // The scaffolded `xmin = table.Column<uint>(type: "xid", rowVersion: true …)` line was REMOVED: xmin is PostgreSQL's own SYSTEM column, present on every table, and listing it fails
                    // with "column name 'xmin' conflicts with a system column name". The model still maps the row version to it (ADR-0029; same precedent as AddRegionAlarmState).
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_space_alarm_sources", x => x.tenant_id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "space_alarm_sources",
                schema: "integrations");
        }
    }
}
