// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageContext : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "context_id",
                schema: "conversations",
                table: "messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "context_kind",
                schema: "conversations",
                table: "messages",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_messages_context_both_or_neither",
                schema: "conversations",
                table: "messages",
                sql: "(context_kind IS NULL) = (context_id IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_messages_context_both_or_neither",
                schema: "conversations",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "context_id",
                schema: "conversations",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "context_kind",
                schema: "conversations",
                table: "messages");
        }
    }
}
