// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixIdentityBindingStatusIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Historically the index filter referenced "Status" = 1 (C# property name, case-sensitive),
            // but the PostgreSQL column is status (lowercase). InitialSchema now creates the correct
            // filter from the start, so on a fresh database this drop-and-recreate is a no-op; it still
            // repairs any database that recorded an older, incorrect index definition.
            migrationBuilder.DropIndex(
                name: "IX_telegram_identity_bindings_tenant_chat_active",
                schema: "telegram",
                table: "telegram_identity_bindings");

            migrationBuilder.CreateIndex(
                name: "IX_telegram_identity_bindings_tenant_chat_active",
                schema: "telegram",
                table: "telegram_identity_bindings",
                columns: new[] { "tenant_id", "telegram_chat_id" },
                filter: "status = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_telegram_identity_bindings_tenant_chat_active",
                schema: "telegram",
                table: "telegram_identity_bindings");

            migrationBuilder.CreateIndex(
                name: "IX_telegram_identity_bindings_tenant_chat_active",
                schema: "telegram",
                table: "telegram_identity_bindings",
                columns: new[] { "tenant_id", "telegram_chat_id" },
                filter: "status = 1");
        }
    }
}
