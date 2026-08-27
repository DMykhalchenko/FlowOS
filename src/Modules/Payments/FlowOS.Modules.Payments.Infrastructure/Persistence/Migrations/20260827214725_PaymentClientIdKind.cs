// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentClientIdKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #4638 — PaymentClientId is now discriminated (Kind, Guid): a CRM client and its linked
            // platform actor are incompatible identity spaces, and every existing client_id column was
            // silently mixing both with no way to tell which a given row named.
            migrationBuilder.DropIndex(
                name: "ix_stored_payment_methods_tenant_client",
                schema: "payments",
                table: "stored_payment_methods");

            migrationBuilder.DropIndex(
                name: "uq_stored_payment_methods_active_token",
                schema: "payments",
                table: "stored_payment_methods");

            // Added NULLABLE, then written, then closed — the same discipline PaymentConnectionOwnerSubject
            // used for owner_kind: EF's generated version defaulted to "", which is not a PaymentClientKind
            // the domain can parse, and every existing row would have carried a value that throws on read.
            migrationBuilder.AddColumn<string>(
                name: "client_kind",
                schema: "payments",
                table: "orders",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "client_kind",
                schema: "payments",
                table: "payments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "client_kind",
                schema: "payments",
                table: "stored_payment_methods",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            // Best-effort backfill: a row's client_id names a CRM client iff a crm.clients row with that
            // id exists in the SAME tenant; otherwise it is treated as a platform actor id. This is not
            // certain for every historical row — a CRM client later deleted or merged would misclassify —
            // but it is correct for the overwhelming majority, and no other signal survives in this
            // column alone. Known limitation, accepted for now (#4638 review): a manual audit of the
            // ambiguous cases is a follow-up, not a blocker for shipping the type fix.
            //
            // The classifying half only runs where crm.clients EXISTS. A Payments migration reading
            // another module's table is a boundary crossing that must at least not be fatal: this
            // context migrates on its own in every integration world (PaymentWebhookEndpointTests
            // migrates PaymentsDbContext and nothing else), so there the schema is simply absent and
            // the plain UPDATE was failing the whole migration with 42P01 — 18 tests down in setup,
            // none of them about payments. Program.cs migrates CRM before Payments, so a real
            // environment takes the classifying branch; a payments-only database is a test world by
            // construction and holds no CRM client to find.
            //
            // It has to be a DO block, and that is not a style choice: PostgreSQL resolves relations
            // when it PARSES a statement, so `CASE WHEN to_regclass(...) IS NOT NULL AND EXISTS
            // (SELECT ... FROM crm.clients)` still fails on a database without the table — the guard
            // never gets to run. Inside PL/pgSQL the branch not taken is never parsed.
            //
            // Curing the crossing itself (a one-time backfill task in Web, the only layer entitled to
            // read two contexts) is #4644, deliberately not this PR.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('crm.clients') IS NOT NULL THEN
                        UPDATE payments.orders o
                        SET client_kind = CASE
                            WHEN EXISTS (SELECT 1 FROM crm.clients c WHERE c.id = o.client_id AND c.tenant_id = o.tenant_id)
                            THEN 'CrmClient' ELSE 'PlatformActor' END
                        WHERE client_kind IS NULL;

                        UPDATE payments.payments p
                        SET client_kind = CASE
                            WHEN EXISTS (SELECT 1 FROM crm.clients c WHERE c.id = p.client_id AND c.tenant_id = p.tenant_id)
                            THEN 'CrmClient' ELSE 'PlatformActor' END
                        WHERE client_kind IS NULL;

                        UPDATE payments.stored_payment_methods m
                        SET client_kind = CASE
                            WHEN EXISTS (SELECT 1 FROM crm.clients c WHERE c.id = m.client_id AND c.tenant_id = m.tenant_id)
                            THEN 'CrmClient' ELSE 'PlatformActor' END
                        WHERE client_kind IS NULL;
                    ELSE
                        UPDATE payments.orders SET client_kind = 'PlatformActor' WHERE client_kind IS NULL;
                        UPDATE payments.payments SET client_kind = 'PlatformActor' WHERE client_kind IS NULL;
                        UPDATE payments.stored_payment_methods SET client_kind = 'PlatformActor' WHERE client_kind IS NULL;
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "client_kind",
                schema: "payments",
                table: "orders",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "client_kind",
                schema: "payments",
                table: "payments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "client_kind",
                schema: "payments",
                table: "stored_payment_methods",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            // Re-created over the new key. Created here rather than declared on the model because EF
            // cannot index the members of a complex property (see PaymentsDbContext) — same pattern as
            // uq_payment_provider_connections_owner_provider (PaymentConnectionOwnerSubject migration).
            migrationBuilder.CreateIndex(
                name: "ix_stored_payment_methods_tenant_client",
                schema: "payments",
                table: "stored_payment_methods",
                columns: new[] { "tenant_id", "client_kind", "client_id" });

            migrationBuilder.CreateIndex(
                name: "uq_stored_payment_methods_active_token",
                schema: "payments",
                table: "stored_payment_methods",
                columns: new[] { "tenant_id", "client_kind", "client_id", "provider", "token_hash" },
                unique: true,
                filter: "status = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_stored_payment_methods_tenant_client",
                schema: "payments",
                table: "stored_payment_methods");

            migrationBuilder.DropIndex(
                name: "uq_stored_payment_methods_active_token",
                schema: "payments",
                table: "stored_payment_methods");

            migrationBuilder.DropColumn(
                name: "client_kind",
                schema: "payments",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "client_kind",
                schema: "payments",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "client_kind",
                schema: "payments",
                table: "stored_payment_methods");

            migrationBuilder.CreateIndex(
                name: "ix_stored_payment_methods_tenant_client",
                schema: "payments",
                table: "stored_payment_methods",
                columns: new[] { "tenant_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "uq_stored_payment_methods_active_token",
                schema: "payments",
                table: "stored_payment_methods",
                columns: new[] { "tenant_id", "client_id", "provider", "token_hash" },
                unique: true,
                filter: "status = 0");
        }
    }
}
