// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentRefundLedgerColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "provider",
                schema: "payments",
                table: "payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "refund_actor_id",
                schema: "payments",
                table: "payments",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "refund_of_payment_id",
                schema: "payments",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "refund_provider_transaction_reference",
                schema: "payments",
                table: "payments",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "refund_source",
                schema: "payments",
                table: "payments",
                type: "integer",
                nullable: true);

            // DEC-069-A (#3419) ruling #2 — one-time deterministic backfill for existing Charge rows,
            // scoped to Kind = 0 (SettlementKind.Charge) since Cash/Comp/WriteOff/Refund rows never touch
            // a provider. PosOperationToken (PrivatBankTerminal) and MonobankInvoiceId are checked first —
            // both are set only by their own provider's flow — with LiqPay as the remaining case, since
            // LiqPay checkout leaves neither column set (its integration is client-redirect only, with no
            // provider-issued identifier stored on the row). Provider is authoritative thereafter; refund
            // dispatch must not fall back to this nullability heuristic once the column exists.
            migrationBuilder.Sql(
                """
                UPDATE payments.payments
                SET provider = CASE
                    WHEN pos_operation_token IS NOT NULL THEN 3
                    WHEN monobank_invoice_id IS NOT NULL THEN 1
                    ELSE 2
                END
                WHERE kind = 0 AND provider IS NULL;
                """);

            // Ruling #4 — the DB-level idempotency guard: at most one Pending Refund-kind (kind = 3) row
            // per order at a time. Raw SQL because EF's fluent API cannot express a filtered index against
            // an enum-as-int comparison this specific.
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX uq_payments_pending_refund
                ON payments.payments (tenant_id, order_id)
                WHERE kind = 3 AND status = 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS payments.uq_payments_pending_refund;");

            migrationBuilder.DropColumn(
                name: "provider",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "refund_actor_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "refund_of_payment_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "refund_provider_transaction_reference",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "refund_source",
                schema: "payments",
                table: "payments");
        }
    }
}
