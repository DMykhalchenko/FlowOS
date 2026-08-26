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
            // #4531 (DEC-093) — the billing cadence a subscription renews on. Explicit backfill:
            // 0 = BillingPeriod.Month for every pre-existing row is BEHAVIOUR-PRESERVING BY CONSTRUCTION,
            // not merely a plausible default — and this holds regardless of which environment the row lives
            // in (a staging row count is the wrong instrument for a claim about prod; peer review, #4531).
            // Before this migration, every renewal charged the flat SubscriptionChargeOptions.MonthlyPrice
            // for ANY plan (that flat charge, ignoring the period actually bought, is the bug #4531 fixes).
            // After, PriceFor(Period=Month) is read instead. MonthlyPriceUah / the env override
            // Platform__Billing__MonthlyPriceUah is unset in both this repo and flowos-ops (grepped), so
            // that flat charge was always the 500m default — the exact figure SubscriptionPlanPricing.
            // PriceFor(BillingPeriod.Month) returns. Old and new renewal amounts are identical for every
            // row this backfill touches, whatever plan it holds — the claim is about the CHARGE FORMULA
            // being unchanged for existing rows, not about how many rows currently exist.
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
