// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderAggregate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0017 / #3442 — payments.order_id was three things at once: the order's identity, the
            // provider's callback key, and the booking it was about. This migration separates them WITHOUT
            // moving any money: the existing string column is RENAMED (never dropped and re-added, which
            // would discard the value a provider matches its callbacks on), and every existing row gets an
            // order of its own carrying that string as its first subject reference.
            //
            // The scaffolded version of this migration altered order_id from text to uuid in place, which
            // would have destroyed exactly that column. Hand-written for that reason.

            migrationBuilder.DropIndex(
                name: "uq_payments_tenant_order_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.RenameColumn(
                name: "order_id",
                schema: "payments",
                table: "payments",
                newName: "provider_order_ref");

            migrationBuilder.AddColumn<int>(
                name: "kind",
                schema: "payments",
                table: "payments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "orders",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount_due_kopecks = table.Column<long>(type: "bigint", nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    subject_refs = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_orders", x => x.id);
                });

            // One order per existing payment row — safe because uq_payments_tenant_order_id guaranteed
            // exactly one payment per order id up to now. The order REUSES the payment's own id, so the
            // link needs no correlation step and the backfill is deterministic.
            //
            // Reschedule carry-forward rows (AcceptedMethod = 'reschedule_carry_forward', DEC-070 step 1)
            // become their own orders here, exactly as they are their own payments today. That leaves them
            // double-counted, unchanged — reconciling them is #3443's call, and this migration must not
            // make it silently.
            migrationBuilder.Sql("""
                INSERT INTO payments.orders (id, tenant_id, client_id, amount_due_kopecks, description, created_at, subject_refs)
                SELECT p.id, p.tenant_id, p.client_id, p.amount_kopecks, p.description, p.created_at, ARRAY[p.provider_order_ref]
                FROM payments.payments p;
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "order_id",
                schema: "payments",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("UPDATE payments.payments SET order_id = id WHERE order_id IS NULL;");

            // A settlement row with no order is not a state this model has, so the column is closed off
            // once the backfill above has run.
            migrationBuilder.Sql("ALTER TABLE payments.payments ALTER COLUMN order_id SET NOT NULL;");

            // A row a host recorded as received away from a provider is Cash; everything else is a Charge
            // (the enum's 0, already the column default). AcceptedMethod is the only marker the old shape
            // carried for that distinction.
            migrationBuilder.Sql("UPDATE payments.payments SET kind = 1 WHERE accepted_method IS NOT NULL;");

            migrationBuilder.CreateIndex(
                name: "ix_payments_tenant_order_id",
                schema: "payments",
                table: "payments",
                columns: new[] { "tenant_id", "order_id" });

            // Still unique per tenant, still the provider's matching key — the name is kept so the
            // constraint's history stays traceable across the rename of the column under it.
            migrationBuilder.CreateIndex(
                name: "uq_payments_tenant_order_id",
                schema: "payments",
                table: "payments",
                columns: new[] { "tenant_id", "provider_order_ref" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_subject_refs",
                schema: "payments",
                table: "orders",
                column: "subject_refs")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_orders_tenant_id",
                schema: "payments",
                table: "orders",
                column: "tenant_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "orders",
                schema: "payments");

            migrationBuilder.DropIndex(
                name: "ix_payments_tenant_order_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "uq_payments_tenant_order_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "order_id",
                schema: "payments",
                table: "payments");

            migrationBuilder.RenameColumn(
                name: "provider_order_ref",
                schema: "payments",
                table: "payments",
                newName: "order_id");

            migrationBuilder.CreateIndex(
                name: "uq_payments_tenant_order_id",
                schema: "payments",
                table: "payments",
                columns: new[] { "tenant_id", "order_id" },
                unique: true);
        }
    }
}
