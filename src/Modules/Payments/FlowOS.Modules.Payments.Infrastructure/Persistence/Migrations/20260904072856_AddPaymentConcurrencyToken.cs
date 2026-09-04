// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    // #5064 — `xmin` is a PostgreSQL SYSTEM column that already exists on every table; it is not a
    // column this migration creates. This migration exists only to move the EF model snapshot forward
    // so a future `dotnet ef migrations add` doesn't try to re-add it — Up/Down are deliberately empty.
    // Same precedent as TelegramLinkCode (#2591, AddTelegramLinkCodeConcurrencyToken): the scaffolded
    // Up/Down bodies did `AddColumn<uint>(name: "xmin", ...)`, which is wrong — it targets a reserved
    // system-column name — so it is removed here rather than left to run.
    /// <inheritdoc />
    public partial class AddPaymentConcurrencyToken : Migration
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
