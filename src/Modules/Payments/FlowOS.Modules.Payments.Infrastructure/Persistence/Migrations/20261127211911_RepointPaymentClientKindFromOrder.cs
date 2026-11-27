// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RepointPaymentClientKindFromOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #11600 — before #11596 (#11601) money recorded by hand for a debt filed under a person was written with client_kind = CrmClient
            // and that person's actor id, so erasure and account merge, which select rows by (client_kind, client_id), never saw it. The order
            // holds the true kind. Only the kind is rewritten, and only where the id is the order's own and the kind differs: a payment of
            // another person or a row already right is untouched. Measured on prod 2026-11-27 (read-only count): 18 rows, 1 tenant, 8 persons.
            migrationBuilder.Sql(
                "UPDATE payments.payments p " +
                "SET client_kind = o.client_kind " +
                "FROM payments.orders o " +
                "WHERE o.id = p.order_id AND p.client_id = o.client_id AND p.client_kind <> o.client_kind;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Irreversible by design: the misfiled kind is not kept anywhere, and restoring it would hide the rows from erasure again.
        }
    }
}
