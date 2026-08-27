// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentConnectionOwnerSubject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-095/ADR-0019 (#4545) — a payment provider connection now belongs to a SUBJECT (a studio
            // or a practitioner), not to a tenant.
            //
            // tenant_id is RENAMED, never dropped-and-re-added: these rows hold live, encrypted merchant
            // credentials whose plaintext exists nowhere else. A drop would destroy them irreversibly, and
            // the credential is not something a studio can simply re-enter — it is issued by the provider.
            migrationBuilder.DropIndex(
                name: "uq_payment_provider_connections_tenant_provider",
                schema: "payments",
                table: "payment_provider_connections");

            migrationBuilder.RenameColumn(
                name: "tenant_id",
                schema: "payments",
                table: "payment_provider_connections",
                newName: "owner_id");

            // Added NULLABLE, then written, then closed. EF's generated version made it NOT NULL with a
            // default of "" — an empty string is not a ConnectionOwnerKind, so every existing row would
            // have carried a value the domain cannot parse, and the failure would surface as a decrypt or
            // a switch throw on a live payment rather than at migration time.
            migrationBuilder.AddColumn<string>(
                name: "owner_kind",
                schema: "payments",
                table: "payment_provider_connections",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            // Every connection that exists predates hoteling and belongs to the studio whose tenant_id it
            // carried. That is the correct value, stated rather than defaulted.
            migrationBuilder.Sql(
                "UPDATE payments.payment_provider_connections SET owner_kind = 'Studio' WHERE owner_kind IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "owner_kind",
                schema: "payments",
                table: "payment_provider_connections",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            // INV-PAY-009's cross-row half, rebuilt over the new key. Created here rather than declared on
            // the model because EF cannot index the members of a complex property (see PaymentsDbContext),
            // which also means the model snapshot does not know about it and will not drop it.
            migrationBuilder.CreateIndex(
                name: "uq_payment_provider_connections_owner_provider",
                schema: "payments",
                table: "payment_provider_connections",
                columns: new[] { "owner_kind", "owner_id", "provider" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Down is only a safe inverse while every row is studio-owned. A practitioner row would be
            // silently mangled: its PlatformActorId would become a tenant_id pointing at no tenant, and
            // its credential — encrypted under the Practitioner purpose — would become undecryptable with
            // no error at rollback time. The recreated (tenant_id, provider) index would also fail outright
            // the moment a studio and a practitioner share a Guid for one provider, which is a case the
            // owner-isolation tests deliberately construct. So this REFUSES rather than mangles: a rollback
            // that cannot be clean must say so while the data is still there (found in review of #4545).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM payments.payment_provider_connections WHERE owner_kind <> 'Studio') THEN
                        RAISE EXCEPTION 'payment.connection_owner_rollback_unsafe: practitioner-owned connections exist; this migration cannot be reverted without losing them';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "uq_payment_provider_connections_owner_provider",
                schema: "payments",
                table: "payment_provider_connections");

            migrationBuilder.DropColumn(
                name: "owner_kind",
                schema: "payments",
                table: "payment_provider_connections");

            migrationBuilder.RenameColumn(
                name: "owner_id",
                schema: "payments",
                table: "payment_provider_connections",
                newName: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_payment_provider_connections_tenant_provider",
                schema: "payments",
                table: "payment_provider_connections",
                columns: new[] { "tenant_id", "provider" },
                unique: true);
        }
    }
}
