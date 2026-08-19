// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Booking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceUniqueActiveBookingPerClientSlot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #3291 — resolve pre-existing duplicates BEFORE the index, or this migration fails the deploy.
            // CREATE UNIQUE INDEX refuses a table that already violates it, and violations exist: the state
            // was creatable precisely because nothing enforced the rule (the guard is check-then-act). The
            // dev database carried 2 such groups when this was written, so "there might be some" is not a
            // hypothetical.
            //
            // Surplus rows are CANCELLED, not deleted: the system allowed them, so the history stays and
            // carries a reason code that says what happened. The earliest request of each group keeps the
            // slot — first commitment wins, which is the same order the guard would have enforced had it
            // been atomic.
            migrationBuilder.Sql("""
                WITH ranked AS (
                    SELECT id,
                           ROW_NUMBER() OVER (PARTITION BY tenant_id, client_id, slot_id
                                              ORDER BY requested_at_utc, id) AS rn
                    FROM booking.bookings
                    WHERE status <> 2
                )
                UPDATE booking.bookings b
                SET status = 2,
                    cancelled_at_utc = COALESCE(b.cancelled_at_utc, now()),
                    cancellation_reason_code = COALESCE(b.cancellation_reason_code, 'duplicate_active_booking_collapsed')
                FROM ranked r
                WHERE b.id = r.id AND r.rn > 1;
                """);

            migrationBuilder.CreateIndex(
                name: "ux_bookings_active_client_slot",
                schema: "booking",
                table: "bookings",
                columns: new[] { "tenant_id", "client_id", "slot_id" },
                unique: true,
                filter: "status <> 2");
        }

        /// <inheritdoc />
        // Drops the index only. The collapse above is NOT reversed: which of two duplicates was the real
        // one is not recoverable from the rows, and re-activating a cancelled booking would assert a
        // commitment nobody made. Down restores the permissiveness, not the duplicates.
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_bookings_active_client_slot",
                schema: "booking",
                table: "bookings");
        }
    }
}
