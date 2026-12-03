// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                schema: "conversations",
                table: "messages",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                // Every message written before the column is somebody's message. An empty default would read as «not Regular» to the
                // index below, and a thread with two old messages would break the index as it is built.
                defaultValue: "Regular");

            migrationBuilder.CreateIndex(
                name: "ux_messages_conversation_welcome",
                schema: "conversations",
                table: "messages",
                columns: new[] { "conversation_id", "kind" },
                unique: true,
                filter: "kind <> 'Regular'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_messages_conversation_welcome",
                schema: "conversations",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "conversations",
                table: "messages");
        }
    }
}
