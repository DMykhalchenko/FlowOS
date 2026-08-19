// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantNotificationChannelDefaults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "email_enabled_by_default",
                schema: "notifications",
                table: "tenant_notification_defaults",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "telegram_enabled_by_default",
                schema: "notifications",
                table: "tenant_notification_defaults",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "email_enabled_by_default",
                schema: "notifications",
                table: "tenant_notification_defaults");

            migrationBuilder.DropColumn(
                name: "telegram_enabled_by_default",
                schema: "notifications",
                table: "tenant_notification_defaults");
        }
    }
}
