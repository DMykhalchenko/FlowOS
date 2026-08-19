// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramBotConfig : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "telegram_bot_configs",
                schema: "telegram",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    webhook_token = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    webhook_secret = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    default_locale = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    enabled_commands = table.Column<string[]>(type: "text[]", nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_telegram_bot_configs", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_telegram_bot_configs_tenant_id",
                schema: "telegram",
                table: "telegram_bot_configs",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_telegram_bot_configs_webhook_token",
                schema: "telegram",
                table: "telegram_bot_configs",
                column: "webhook_token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "telegram_bot_configs",
                schema: "telegram");
        }
    }
}
