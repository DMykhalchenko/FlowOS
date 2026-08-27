// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderPayee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-094 rule 1 (#4544) — an order now names WHO is owed it, which under hoteling is the
            // event's owner and not the venue it happens in.
            //
            // Added NULLABLE, written, then closed — the same three steps #4545 used for the connection's
            // own owner, and for the same reason: EF's generated version made both columns NOT NULL with
            // defaults of "" and the empty Guid, and neither is a value the domain can read. Every
            // existing order would have carried an unparseable kind and an unowned payee, and the failure
            // would have surfaced as a refused checkout on a live booking rather than here.
            migrationBuilder.AddColumn<Guid>(
                name: "payee_id",
                schema: "payments",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payee_kind",
                schema: "payments",
                table: "orders",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            // Every order that exists predates hoteling and is owed to the studio it was opened in. That
            // is the correct value, stated rather than defaulted — and it is what keeps the routing this
            // change introduces a no-op for every order already in the database.
            migrationBuilder.Sql(
                "UPDATE payments.orders SET payee_kind = 'Studio', payee_id = tenant_id WHERE payee_kind IS NULL;");

            migrationBuilder.AlterColumn<Guid>(
                name: "payee_id",
                schema: "payments",
                table: "orders",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "payee_kind",
                schema: "payments",
                table: "orders",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping these loses the practitioner-owned payees outright: for a Studio payee the value
            // is recoverable from tenant_id, but a practitioner's is recorded nowhere else. Refuse rather
            // than destroy it silently — the same rule #4545's Down follows.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM payments.orders WHERE payee_kind <> 'Studio') THEN
                        RAISE EXCEPTION 'payments.orders carries practitioner-owned payees (#4544); dropping payee_kind/payee_id would destroy the only record of who is owed. Re-point those orders before reverting.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "payee_id",
                schema: "payments",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "payee_kind",
                schema: "payments",
                table: "orders");
        }
    }
}
