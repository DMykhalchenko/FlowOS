// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformMessengerBindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platform_messenger_bindings",
                schema: "messenger",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    surface = table.Column<int>(type: "integer", nullable: false),
                    page_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    page_scoped_user_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    display_name = table.Column<string>(type: "text", nullable: true),
                    locale_code = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    failure_code = table.Column<string>(type: "text", nullable: true),
                    revocation_reason = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    activated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revoked_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_message_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_messenger_bindings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_platform_messenger_bindings_actor",
                schema: "messenger",
                table: "platform_messenger_bindings",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_platform_messenger_bindings_actor_surface_active",
                schema: "messenger",
                table: "platform_messenger_bindings",
                columns: new[] { "actor_id", "surface" },
                unique: true,
                filter: "status = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_platform_messenger_bindings_code",
                schema: "messenger",
                table: "platform_messenger_bindings",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_platform_messenger_bindings_page_surface_psid_active",
                schema: "messenger",
                table: "platform_messenger_bindings",
                columns: new[] { "page_id", "surface", "page_scoped_user_id" },
                unique: true,
                filter: "status = 'Active'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "platform_messenger_bindings",
                schema: "messenger");
        }
    }
}
