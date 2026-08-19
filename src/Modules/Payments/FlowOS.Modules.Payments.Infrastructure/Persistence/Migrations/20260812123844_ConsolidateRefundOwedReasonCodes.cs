// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Payments.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConsolidateRefundOwedReasonCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #3824 — three of the five values MarkRefundOwed had written on live rows named the same
            // fact (money settled against an order that turned out void) under different spellings,
            // decided by which writer's race won: payment.order_voided (#3699's void-time sweep),
            // payment.completed_against_voided_order (the inline LiqPay-callback case), and
            // membership_purchase.cancelled_after_settlement (the void-refused branch, #3821).
            // payment.settled_after_order_voided (#3821's settlement-side handler) is already the
            // canonical spelling going forward (RefundOwedReason.SettledAfterOrderVoided) — everything
            // else folds into it. booking.cancelled is a genuinely different fact (the client cancelled)
            // and is left untouched.
            migrationBuilder.Sql(
                """
                UPDATE payments.payments
                SET refund_reason = 'payment.settled_after_order_voided'
                WHERE refund_reason IN (
                    'payment.order_voided',
                    'payment.completed_against_voided_order',
                    'membership_purchase.cancelled_after_settlement'
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deliberately not reversible to the original per-writer spelling — the three folded values
            // are indistinguishable once merged, and guessing which writer a given row came from would
            // invent a fact the data no longer carries. Down is a no-op: the merged rows stay merged.
        }
    }
}
