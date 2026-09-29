// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    // #6234 — `xmin` is a PostgreSQL SYSTEM column that already exists on every table; it is not a column this
    // migration creates. This migration exists only to move the EF model snapshot forward so a future
    // `dotnet ef migrations add` doesn't try to re-add it — Up/Down are deliberately empty. Same precedent as
    // Payment (#5064, AddPaymentConcurrencyToken): the scaffolded bodies did `AddColumn<uint>(name: "xmin")`,
    // which targets a reserved system-column name and would fail, so they are removed rather than left to run.
    /// <inheritdoc />
    public partial class AddSessionInterestRequestConcurrencyToken : Migration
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
