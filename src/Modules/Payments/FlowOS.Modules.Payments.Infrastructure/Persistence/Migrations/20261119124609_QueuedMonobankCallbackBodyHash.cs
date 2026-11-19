// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QueuedMonobankCallbackBodyHash : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_queued_monobank_callbacks_tenant_invoice_kind",
                schema: "payments",
                table: "queued_monobank_callbacks");

            migrationBuilder.AddColumn<string>(
                name: "body_hash",
                schema: "payments",
                table: "queued_monobank_callbacks",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "uq_queued_monobank_callbacks_tenant_invoice_kind_body",
                schema: "payments",
                table: "queued_monobank_callbacks",
                columns: new[] { "tenant_id", "monobank_invoice_id", "is_wallet_callback", "body_hash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_queued_monobank_callbacks_tenant_invoice_kind_body",
                schema: "payments",
                table: "queued_monobank_callbacks");

            migrationBuilder.DropColumn(
                name: "body_hash",
                schema: "payments",
                table: "queued_monobank_callbacks");

            migrationBuilder.CreateIndex(
                name: "uq_queued_monobank_callbacks_tenant_invoice_kind",
                schema: "payments",
                table: "queued_monobank_callbacks",
                columns: new[] { "tenant_id", "monobank_invoice_id", "is_wallet_callback" },
                unique: true);
        }
    }
}
