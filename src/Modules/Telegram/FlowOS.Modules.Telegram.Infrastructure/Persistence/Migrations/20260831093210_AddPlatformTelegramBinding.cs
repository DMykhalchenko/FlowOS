// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformTelegramBinding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platform_telegram_bindings",
                schema: "telegram",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    telegram_user_id = table.Column<long>(type: "bigint", nullable: true),
                    telegram_chat_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_telegram_bindings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_platform_telegram_bindings_actor",
                schema: "telegram",
                table: "platform_telegram_bindings",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_platform_telegram_bindings_code",
                schema: "telegram",
                table: "platform_telegram_bindings",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_platform_telegram_bindings_telegram_user",
                schema: "telegram",
                table: "platform_telegram_bindings",
                column: "telegram_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "platform_telegram_bindings",
                schema: "telegram");
        }
    }
}
