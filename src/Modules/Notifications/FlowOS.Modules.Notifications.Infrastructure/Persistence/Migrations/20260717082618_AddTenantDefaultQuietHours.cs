// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantDefaultQuietHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "quiet_hours_enabled",
                schema: "notifications",
                table: "tenant_notification_defaults",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "quiet_hours_end",
                schema: "notifications",
                table: "tenant_notification_defaults",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(7, 0, 0));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "quiet_hours_start",
                schema: "notifications",
                table: "tenant_notification_defaults",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(22, 0, 0));

            migrationBuilder.AddColumn<string>(
                name: "quiet_hours_time_zone_id",
                schema: "notifications",
                table: "tenant_notification_defaults",
                type: "text",
                nullable: false,
                defaultValue: "UTC");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "quiet_hours_enabled",
                schema: "notifications",
                table: "tenant_notification_defaults");

            migrationBuilder.DropColumn(
                name: "quiet_hours_end",
                schema: "notifications",
                table: "tenant_notification_defaults");

            migrationBuilder.DropColumn(
                name: "quiet_hours_start",
                schema: "notifications",
                table: "tenant_notification_defaults");

            migrationBuilder.DropColumn(
                name: "quiet_hours_time_zone_id",
                schema: "notifications",
                table: "tenant_notification_defaults");
        }
    }
}
