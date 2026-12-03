// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #12071 — an operator's dunning hold outlived its case of non-payment (a payment, a grant, a cancellation or a resubscription left
    /// it set), and the charge sweep skips held rows, so such a row was never renewed again. The code now ends the hold with the case; this
    /// lifts the ones already left behind: a hold is put only on a PastDue row (`StopDunning`), so any other status means its case is over.
    /// Status is stored by ordinal (2 = PastDue). Down does nothing: a hold that should not have been there is not put back.
    /// </summary>
    public partial class ClearDunningHoldOutsidePastDue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE platform.subscriptions SET dunning_held_at = NULL WHERE dunning_held_at IS NOT NULL AND status <> 2;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
