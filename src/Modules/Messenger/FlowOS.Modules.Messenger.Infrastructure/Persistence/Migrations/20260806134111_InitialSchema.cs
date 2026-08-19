// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "messenger");

            migrationBuilder.CreateTable(
                name: "messenger_identity_bindings",
                schema: "messenger",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    page_scoped_user_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    surface = table.Column<int>(type: "integer", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "text", nullable: true),
                    locale_code = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revocation_reason = table.Column<string>(type: "text", nullable: true),
                    last_message_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_messenger_identity_bindings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "messenger_page_connections",
                schema: "messenger",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    surface = table.Column<int>(type: "integer", nullable: false),
                    page_access_token = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    connected_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_healthy_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    degraded_since_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    degrade_reason = table.Column<string>(type: "text", nullable: true),
                    disconnected_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_messenger_page_connections", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_messenger_identity_bindings_tenant_actor_page_surface_active",
                schema: "messenger",
                table: "messenger_identity_bindings",
                columns: new[] { "tenant_id", "actor_id", "page_id", "surface" },
                unique: true,
                filter: "status = 1");

            migrationBuilder.CreateIndex(
                name: "IX_messenger_identity_bindings_tenant_page_surface_psid",
                schema: "messenger",
                table: "messenger_identity_bindings",
                columns: new[] { "tenant_id", "page_id", "surface", "page_scoped_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_messenger_page_connections_tenant_page_surface",
                schema: "messenger",
                table: "messenger_page_connections",
                columns: new[] { "tenant_id", "page_id", "surface" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_messenger_page_connections_tenant_surface_live",
                schema: "messenger",
                table: "messenger_page_connections",
                columns: new[] { "tenant_id", "surface" },
                filter: "status <> 3");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "messenger_identity_bindings",
                schema: "messenger");

            migrationBuilder.DropTable(
                name: "messenger_page_connections",
                schema: "messenger");
        }
    }
}
