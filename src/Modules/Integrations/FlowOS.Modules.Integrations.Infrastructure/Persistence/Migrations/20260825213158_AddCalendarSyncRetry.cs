// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarSyncRetry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "next_retry_at_utc",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pending_end_utc",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pending_location",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pending_start_utc",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pending_title",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_tenant_calendar_sync_records_state_next_retry_at_utc",
                schema: "integrations",
                table: "tenant_calendar_sync_records",
                columns: new[] { "state", "next_retry_at_utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_tenant_calendar_sync_records_state_next_retry_at_utc",
                schema: "integrations",
                table: "tenant_calendar_sync_records");

            migrationBuilder.DropColumn(
                name: "next_retry_at_utc",
                schema: "integrations",
                table: "tenant_calendar_sync_records");

            migrationBuilder.DropColumn(
                name: "pending_end_utc",
                schema: "integrations",
                table: "tenant_calendar_sync_records");

            migrationBuilder.DropColumn(
                name: "pending_location",
                schema: "integrations",
                table: "tenant_calendar_sync_records");

            migrationBuilder.DropColumn(
                name: "pending_start_utc",
                schema: "integrations",
                table: "tenant_calendar_sync_records");

            migrationBuilder.DropColumn(
                name: "pending_title",
                schema: "integrations",
                table: "tenant_calendar_sync_records");
        }
    }
}
