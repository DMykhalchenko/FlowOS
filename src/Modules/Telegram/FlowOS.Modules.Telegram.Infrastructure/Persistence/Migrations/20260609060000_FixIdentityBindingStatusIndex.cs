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
            // The original index was created with filter "Status" = 1 (C# property name, case-sensitive).
            // PostgreSQL column is named status (lowercase), so the filter was referencing a non-existent column.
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
                filter: "\"Status\" = 1");
        }
    }
}
