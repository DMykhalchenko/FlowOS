// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessengerPageConnectionPageName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "page_name",
                schema: "messenger",
                table: "messenger_page_connections",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "page_name",
                schema: "messenger",
                table: "messenger_page_connections");
        }
    }
}
