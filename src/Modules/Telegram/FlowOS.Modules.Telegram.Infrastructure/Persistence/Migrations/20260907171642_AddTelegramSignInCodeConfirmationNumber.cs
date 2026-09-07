// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramSignInCodeConfirmationNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "confirmation_attempts",
                schema: "telegram",
                table: "telegram_sign_in_codes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "confirmation_number",
                schema: "telegram",
                table: "telegram_sign_in_codes",
                type: "character varying(8)",
                maxLength: 8,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "confirmed_at_utc",
                schema: "telegram",
                table: "telegram_sign_in_codes",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "confirmation_attempts",
                schema: "telegram",
                table: "telegram_sign_in_codes");

            migrationBuilder.DropColumn(
                name: "confirmation_number",
                schema: "telegram",
                table: "telegram_sign_in_codes");

            migrationBuilder.DropColumn(
                name: "confirmed_at_utc",
                schema: "telegram",
                table: "telegram_sign_in_codes");
        }
    }
}
