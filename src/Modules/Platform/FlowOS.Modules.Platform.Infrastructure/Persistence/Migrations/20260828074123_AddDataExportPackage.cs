// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDataExportPackage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "data_export_packages",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    privacy_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    artifact_ref = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    requested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    built_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failure_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    // The scaffolded `xmin = table.Column<uint>(type: "xid", rowVersion: true …)` line was
                    // REMOVED here, exactly as in AddTelegramLinkCodeConcurrencyToken (#2591): xmin is
                    // PostgreSQL's own system column on every table, and CREATE TABLE fails with "column
                    // name 'xmin' conflicts with a system column name" if it is listed. The model still
                    // maps it, which is where the optimistic-concurrency behaviour comes from.
                    link_expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    link_last_used_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    link_max_uses = table.Column<int>(type: "integer", nullable: true),
                    link_token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    link_use_count = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_data_export_packages", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "uq_data_export_packages_privacy_request",
                schema: "platform",
                table: "data_export_packages",
                column: "privacy_request_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "data_export_packages",
                schema: "platform");
        }
    }
}
