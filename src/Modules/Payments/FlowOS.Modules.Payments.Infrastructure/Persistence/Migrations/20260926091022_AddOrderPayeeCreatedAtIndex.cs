// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderPayeeCreatedAtIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #6293 — serves GetByPayeeInWindowAsync/GetByPayeeAsync (the Teacher facet's «Оплати» read
            // path): without it, a payee-scoped window query is a seq scan of every order ever placed.
            // EF cannot declare an index on a ComplexProperty's own members (see the OnModelCreating
            // comment beside Order.Payee's mapping / the PaymentConnectionOwnerSubject migration's own
            // precedent for the same limitation), so this is a raw index, owned by this migration and
            // invisible to the model snapshot.
            migrationBuilder.Sql(
                "CREATE INDEX ix_orders_payee_created_at ON payments.orders (payee_kind, payee_id, created_at);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX payments.ix_orders_payee_created_at;");
        }
    }
}
