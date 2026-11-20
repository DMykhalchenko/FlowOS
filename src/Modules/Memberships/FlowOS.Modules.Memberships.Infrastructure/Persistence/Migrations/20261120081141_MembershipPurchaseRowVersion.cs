// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence.Migrations
{
    // ADR-0029 / #10937 L3 — `xmin` is a PostgreSQL SYSTEM column that already exists on every table; it is not a column this migration creates. It exists only to move the EF model snapshot
    // forward so a future `dotnet ef migrations add` does not try to add it — Up/Down are deliberately empty. Same precedent as MembershipRowVersion (#8798): the scaffolded body did
    // `AddColumn<uint>(name: "xmin")`, which targets a reserved system-column name and would fail, so it is removed rather than left to run.
    /// <inheritdoc />
    public partial class MembershipPurchaseRowVersion : Migration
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
