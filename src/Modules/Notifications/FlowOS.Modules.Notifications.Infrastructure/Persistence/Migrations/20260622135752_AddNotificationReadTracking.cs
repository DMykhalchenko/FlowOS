// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationReadTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_read",
                schema: "notifications",
                table: "notification_requests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "read_at_utc",
                schema: "notifications",
                table: "notification_requests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_requests_tenant_unread",
                schema: "notifications",
                table: "notification_requests",
                columns: new[] { "tenant_id", "is_read" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_notification_requests_tenant_unread",
                schema: "notifications",
                table: "notification_requests");

            migrationBuilder.DropColumn(
                name: "is_read",
                schema: "notifications",
                table: "notification_requests");

            migrationBuilder.DropColumn(
                name: "read_at_utc",
                schema: "notifications",
                table: "notification_requests");
        }
    }
}
