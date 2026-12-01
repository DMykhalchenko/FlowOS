// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QueuedLiqPayCallbacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "queued_liqpay_callbacks",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_order_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    data_ciphertext = table.Column<string>(type: "text", nullable: false),
                    signature = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_queued_liqpay_callbacks", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_queued_liqpay_callbacks_status_received_at",
                schema: "payments",
                table: "queued_liqpay_callbacks",
                columns: new[] { "status", "received_at" });

            migrationBuilder.CreateIndex(
                name: "uq_queued_liqpay_callbacks_tenant_order_ref_body",
                schema: "payments",
                table: "queued_liqpay_callbacks",
                columns: new[] { "tenant_id", "provider_order_ref", "body_hash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "queued_liqpay_callbacks",
                schema: "payments");
        }
    }
}
