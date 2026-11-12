// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessengerPageConnectionTokenGrant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "token_grant",
                schema: "messenger",
                table: "messenger_page_connections",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "User");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "token_grant",
                schema: "messenger",
                table: "messenger_page_connections");
        }
    }
}
