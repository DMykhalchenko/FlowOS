// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence.Migrations
{
    // #2591 — `xmin` is a PostgreSQL SYSTEM column that already exists on every table; it is not a
    // column this migration creates. This migration exists only to move the EF model snapshot forward
    // so future `dotnet ef migrations add` diffs don't try to re-add it — Up/Down are deliberately empty.
    // (The scaffolded Up/Down bodies did `AddColumn<uint>(name: "xmin", ...)`, which is wrong: it would
    // either fail against the reserved system-column name or, if it somehow succeeded, shadow the real
    // one. Left empty on purpose.)
    /// <inheritdoc />
    public partial class AddTelegramLinkCodeConcurrencyToken : Migration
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
