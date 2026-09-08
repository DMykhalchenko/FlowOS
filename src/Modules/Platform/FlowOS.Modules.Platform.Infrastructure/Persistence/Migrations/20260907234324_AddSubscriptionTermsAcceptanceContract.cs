// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionTermsAcceptanceContract : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_subscription_accepted_terms_subscription_id_kind",
                schema: "platform",
                table: "subscription_accepted_terms");

            migrationBuilder.AddColumn<string>(
                name: "acceptance_order_id",
                schema: "platform",
                table: "subscription_accepted_terms",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "accepted_at",
                schema: "platform",
                table: "subscription_accepted_terms",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            // #5364 — the two columns above default to '' / 0001-01-01, which would detach EVERY acceptance
            // already recorded from the contract it belongs to: the parent's terms_acceptance_order_id would
            // no longer match any child row, so CurrentAcceptedTerms would read EMPTY for every existing
            // subscriber — the evidence of what they accepted would vanish from the read model while still
            // sitting in the table. The rows are the record of a concluded contract, so they are re-attached
            // to the one they were always part of: the subscription's own accepting order. Runs BEFORE the
            // unique index is created — it is the backfill that makes the rows distinct under it.
            migrationBuilder.Sql(@"
                UPDATE platform.subscription_accepted_terms AS t
                SET acceptance_order_id = COALESCE(s.terms_acceptance_order_id, ''),
                    accepted_at = COALESCE(s.terms_accepted_at, t.accepted_at)
                FROM platform.subscriptions AS s
                WHERE s.id = t.subscription_id;");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_accepted_terms_subscription_id_acceptance_orde~",
                schema: "platform",
                table: "subscription_accepted_terms",
                columns: new[] { "subscription_id", "acceptance_order_id", "kind" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_subscription_accepted_terms_subscription_id_acceptance_orde~",
                schema: "platform",
                table: "subscription_accepted_terms");

            migrationBuilder.DropColumn(
                name: "acceptance_order_id",
                schema: "platform",
                table: "subscription_accepted_terms");

            migrationBuilder.DropColumn(
                name: "accepted_at",
                schema: "platform",
                table: "subscription_accepted_terms");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_accepted_terms_subscription_id_kind",
                schema: "platform",
                table: "subscription_accepted_terms",
                columns: new[] { "subscription_id", "kind" },
                unique: true);
        }
    }
}
