// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerInstagramConnections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "practitioner_instagram_connections",
                schema: "messenger",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instagram_user_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    username = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    account_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    connected_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    disconnected_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_practitioner_instagram_connections", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_practitioner_instagram_connections_actor",
                schema: "messenger",
                table: "practitioner_instagram_connections",
                column: "actor_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_practitioner_instagram_connections_ig_user_connected",
                schema: "messenger",
                table: "practitioner_instagram_connections",
                column: "instagram_user_id",
                unique: true,
                filter: "status = 'Connected'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "practitioner_instagram_connections",
                schema: "messenger");
        }
    }
}
