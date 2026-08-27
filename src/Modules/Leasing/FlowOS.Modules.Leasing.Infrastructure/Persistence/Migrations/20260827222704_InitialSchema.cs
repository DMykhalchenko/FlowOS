// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "leasing");

            migrationBuilder.CreateTable(
                name: "rent_charges",
                schema: "leasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lease_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurrence_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    amount_kopecks = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    waived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    terminal_reason_code = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    payer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payer_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rent_charges", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rent_charges_lease_id",
                schema: "leasing",
                table: "rent_charges",
                column: "lease_id");

            migrationBuilder.CreateIndex(
                name: "ix_rent_charges_tenant_id",
                schema: "leasing",
                table: "rent_charges",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_rent_charges_tenant_occurrence_ref",
                schema: "leasing",
                table: "rent_charges",
                columns: new[] { "tenant_id", "occurrence_ref" },
                unique: true);

            // The PAYER's own list — "what do I owe", which crosses tenants by construction (a teacher
            // rents from several venues). Owned by the migration rather than declared on the model:
            // EF cannot index the members of a complex property, so `HasIndex("Payer_Kind", …)` fails at
            // model build. It is therefore invisible to the snapshot, and a future `migrations add` will
            // neither manage nor drop it. Same arrangement as uq_payment_connection_owner in Payments.
            migrationBuilder.Sql(
                "CREATE INDEX ix_rent_charges_payer ON leasing.rent_charges (payer_kind, payer_id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropped explicitly: DropTable would take it, but the index is not in the model snapshot,
            // so nothing else in this file accounts for it.
            migrationBuilder.Sql("DROP INDEX IF EXISTS leasing.ix_rent_charges_payer;");

            migrationBuilder.DropTable(
                name: "rent_charges",
                schema: "leasing");
        }
    }
}
