// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    // #9069 — `xmin` is a PostgreSQL SYSTEM column that already exists on every table; this migration only moves the
    // model snapshot forward, so Up/Down are deliberately empty (same as AddPaymentConcurrencyToken, #5064: the
    // scaffolded AddColumn targets a reserved system-column name and would fail).
    /// <inheritdoc />
    public partial class AddPaymentProviderConnectionConcurrencyToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
