// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueActivePlatformBindingIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #5991 — refuse with the COUNT, not with a bare 23505 from CREATE UNIQUE INDEX. Repair the pairs
            // (#5975) before this runs.
            migrationBuilder.Sql(@"
DO $$
DECLARE dup_users integer;
BEGIN
    SELECT count(*) INTO dup_users FROM (
        SELECT telegram_user_id FROM telegram.platform_telegram_bindings
        WHERE activated_at_utc IS NOT NULL AND ""RevokedAtUtc"" IS NULL
        GROUP BY telegram_user_id HAVING count(*) > 1) d;
    IF dup_users > 0 THEN
        RAISE EXCEPTION 'telegram.platform_binding_active_duplicates: % Telegram account(s) are the active binding of more than one person; repair them (#5975) before applying ux_platform_telegram_bindings_active_user (#5991)', dup_users;
    END IF;
END $$;");

            migrationBuilder.CreateIndex(
                name: "ux_platform_telegram_bindings_active_user",
                schema: "telegram",
                table: "platform_telegram_bindings",
                column: "telegram_user_id",
                unique: true,
                filter: "activated_at_utc IS NOT NULL AND \"RevokedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_platform_telegram_bindings_active_user",
                schema: "telegram",
                table: "platform_telegram_bindings");
        }
    }
}
