// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionBillingPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #4531 (DEC-093) — the billing cadence a subscription renews on. Explicit backfill: every
            // existing row predates this column and is a grandfathered trial that ran at the legacy flat
            // monthly cadence (PlatformBillingOptions), so 0 = BillingPeriod.Month is the correct value for
            // all of them, not an arbitrary default.
            migrationBuilder.AddColumn<int>(
                name: "period",
                schema: "platform",
                table: "subscriptions",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "period",
                schema: "platform",
                table: "subscriptions");
        }
    }
}
