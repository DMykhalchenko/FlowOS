// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "integrations");

            migrationBuilder.CreateTable(
                name: "external_accounts",
                schema: "integrations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<int>(type: "integer", nullable: false),
                    capability = table.Column<int>(type: "integer", nullable: false),
                    external_account_reference = table.Column<string>(type: "text", nullable: false),
                    access_token_ref = table.Column<string>(type: "text", nullable: false),
                    refresh_token_ref = table.Column<string>(type: "text", nullable: true),
                    access_token_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_connected = table.Column<bool>(type: "boolean", nullable: false),
                    credential_version = table.Column<int>(type: "integer", nullable: false),
                    connected_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_external_accounts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "integration_event_log",
                schema: "integrations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<int>(type: "integer", nullable: false),
                    capability = table.Column<int>(type: "integer", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    error_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    detail = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integration_event_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tenant_integrations",
                schema: "integrations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<int>(type: "integer", nullable: false),
                    capability = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    last_sync_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "text", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_integrations", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_external_accounts_tenant_id",
                schema: "integrations",
                table: "external_accounts",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_integration_event_log_idempotency_key",
                schema: "integrations",
                table: "integration_event_log",
                column: "idempotency_key");

            migrationBuilder.CreateIndex(
                name: "ix_integration_event_log_tenant_id",
                schema: "integrations",
                table: "integration_event_log",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_tenant_integrations_tenant_id",
                schema: "integrations",
                table: "tenant_integrations",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_tenant_integrations_tenant_provider_capability",
                schema: "integrations",
                table: "tenant_integrations",
                columns: new[] { "tenant_id", "provider", "capability" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "external_accounts",
                schema: "integrations");

            migrationBuilder.DropTable(
                name: "integration_event_log",
                schema: "integrations");

            migrationBuilder.DropTable(
                name: "tenant_integrations",
                schema: "integrations");
        }
    }
}
