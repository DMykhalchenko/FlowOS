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

            // #4644 — this migration no longer reads crm.clients: a Payments migration reaching into
            // another module's schema is exactly the crossing #4638's review flagged (it also broke
            // PaymentWebhookEndpointTests, which migrates PaymentsDbContext alone and has no crm schema
            // to find). Every existing row is provisionally 'PlatformActor', the same default every row
            // gets on a payments-only database; PersonalDataProjectionBackfillJob's sibling in Web —
            // ClientKindClassificationBackfillJob — reclassifies to 'CrmClient' afterward, where reading
            // both CrmDbContext and PaymentsDbContext together is legitimate. See
            // MigrationSqlDoesNotCrossModuleSchemaGuardTests for the guard that keeps a future migration
            // from reintroducing this crossing.
            migrationBuilder.Sql("""
                UPDATE payments.orders SET client_kind = 'PlatformActor' WHERE client_kind IS NULL;
                UPDATE payments.payments SET client_kind = 'PlatformActor' WHERE client_kind IS NULL;
                UPDATE payments.stored_payment_methods SET client_kind = 'PlatformActor' WHERE client_kind IS NULL;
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
                // status 0 is StoredPaymentMethodStatus.Active (values are written out in the enum, #8701)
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
                // status 0 is StoredPaymentMethodStatus.Active (values are written out in the enum, #8701)
                filter: "status = 0");
        }
    }
}
