// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStoredPaymentMethodTokenHash : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_stored_payment_methods_active_token",
                schema: "payments",
                table: "stored_payment_methods");

            migrationBuilder.AlterColumn<string>(
                name: "provider_token",
                schema: "payments",
                table: "stored_payment_methods",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(256)",
                oldMaxLength: 256);

            migrationBuilder.AddColumn<string>(
                name: "token_hash",
                schema: "payments",
                table: "stored_payment_methods",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "uq_stored_payment_methods_active_token",
                schema: "payments",
                table: "stored_payment_methods",
                columns: new[] { "tenant_id", "client_id", "provider", "token_hash" },
                unique: true,
                filter: "status = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_stored_payment_methods_active_token",
                schema: "payments",
                table: "stored_payment_methods");

            migrationBuilder.DropColumn(
                name: "token_hash",
                schema: "payments",
                table: "stored_payment_methods");

            migrationBuilder.AlterColumn<string>(
                name: "provider_token",
                schema: "payments",
                table: "stored_payment_methods",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.CreateIndex(
                name: "uq_stored_payment_methods_active_token",
                schema: "payments",
                table: "stored_payment_methods",
                columns: new[] { "tenant_id", "client_id", "provider", "provider_token" },
                unique: true,
                filter: "status = 0");
        }
    }
}
