// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramAnnouncementChannelAndGroupLinkCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "telegram_announcement_channels",
                schema: "telegram",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telegram_chat_id = table.Column<long>(type: "bigint", nullable: false),
                    chat_title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    registered_by_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registered_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_by_actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revocation_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_telegram_announcement_channels", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "telegram_group_link_codes",
                schema: "telegram",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    issued_by_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consumed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                    // xmin is NOT created here — it is PostgreSQL's own system column on every table
                    // (see AddTelegramLinkCodeConcurrencyToken), and CREATE TABLE would fail with
                    // "column name 'xmin' conflicts with a system column name" if it were listed.
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_telegram_group_link_codes", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_telegram_announcement_channels_chat_active",
                schema: "telegram",
                table: "telegram_announcement_channels",
                column: "telegram_chat_id",
                unique: true,
                filter: "status = 0");

            migrationBuilder.CreateIndex(
                name: "IX_telegram_announcement_channels_tenant",
                schema: "telegram",
                table: "telegram_announcement_channels",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_telegram_group_link_codes_tenant_code",
                schema: "telegram",
                table: "telegram_group_link_codes",
                columns: new[] { "tenant_id", "code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "telegram_announcement_channels",
                schema: "telegram");

            migrationBuilder.DropTable(
                name: "telegram_group_link_codes",
                schema: "telegram");
        }
    }
}
