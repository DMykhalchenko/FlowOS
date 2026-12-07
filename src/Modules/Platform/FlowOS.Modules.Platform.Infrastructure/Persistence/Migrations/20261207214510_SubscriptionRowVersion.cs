// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    // ADR-0029 / #12370 — `xmin` is a PostgreSQL system column that already exists on every table. This migration only moves the EF model
    // snapshot forward; the scaffolded AddColumn would target the reserved name and fail, so Up/Down are deliberately empty.
    /// <inheritdoc />
    public partial class SubscriptionRowVersion : Migration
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
