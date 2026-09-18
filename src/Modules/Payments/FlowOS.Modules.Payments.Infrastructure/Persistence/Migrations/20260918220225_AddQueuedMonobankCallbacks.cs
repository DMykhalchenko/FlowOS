// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQueuedMonobankCallbacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "queued_monobank_callbacks",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    monobank_invoice_id = table.Column<string>(type: "text", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_wallet_callback = table.Column<bool>(type: "boolean", nullable: false),
                    raw_body_ciphertext = table.Column<string>(type: "text", nullable: false),
                    x_sign_base64 = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_queued_monobank_callbacks", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_queued_monobank_callbacks_status_received_at",
                schema: "payments",
                table: "queued_monobank_callbacks",
                columns: new[] { "status", "received_at" });

            migrationBuilder.CreateIndex(
                name: "uq_queued_monobank_callbacks_tenant_invoice_kind",
                schema: "payments",
                table: "queued_monobank_callbacks",
                columns: new[] { "tenant_id", "monobank_invoice_id", "is_wallet_callback" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "queued_monobank_callbacks",
                schema: "payments");
        }
    }
}
