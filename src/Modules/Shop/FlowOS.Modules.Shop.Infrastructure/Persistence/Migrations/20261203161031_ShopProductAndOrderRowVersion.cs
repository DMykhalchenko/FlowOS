// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Shop.Infrastructure.Persistence.Migrations
{
    // #12073 — `xmin` is a PostgreSQL system column every row already has; the migration only records the concurrency token in the model, so it has no schema to change.
    /// <inheritdoc />
    public partial class ShopProductAndOrderRowVersion : Migration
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
