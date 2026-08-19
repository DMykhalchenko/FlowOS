// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMonobankInvoiceId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "monobank_invoice_id",
                schema: "payments",
                table: "payments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "uq_payments_monobank_invoice_id",
                schema: "payments",
                table: "payments",
                column: "monobank_invoice_id",
                unique: true,
                filter: "monobank_invoice_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_payments_monobank_invoice_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "monobank_invoice_id",
                schema: "payments",
                table: "payments");
        }
    }
}
