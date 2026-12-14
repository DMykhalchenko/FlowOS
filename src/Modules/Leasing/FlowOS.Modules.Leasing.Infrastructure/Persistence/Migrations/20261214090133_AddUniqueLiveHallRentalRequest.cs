// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueLiveHallRentalRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #8013 (owner, 2026-12-14): before the index, a request asked twice for the same window is withdrawn. Of each (landlord, hall, requester,
            // window) group of live rows (Pending 0, Confirmed 1) one stays — the Confirmed one, else the oldest — and every other PENDING row becomes
            // Cancelled (status 3) by the requester (0), as if the teacher had withdrawn it. A Pending row holds no lease and no charge, so nothing else
            // moves. Two Confirmed rows are not touched: they cannot exist (a confirmed window is taken), and if they do the index below fails loudly.
            migrationBuilder.Sql(
                """
                WITH ranked AS (
                    SELECT id, row_number() OVER (
                        PARTITION BY tenant_id, hall_id, requester_actor_id, window_start_utc, window_end_utc
                        ORDER BY (status = 1) DESC, requested_at, id) AS keep_rank
                    FROM leasing.hall_rental_requests
                    WHERE status IN (0, 1))
                UPDATE leasing.hall_rental_requests AS r
                SET status = 3, cancelled_at = now(), cancelled_by = 0, reason_code = 'hall_rental.duplicate_request'
                FROM ranked
                WHERE r.id = ranked.id AND ranked.keep_rank > 1 AND r.status = 0;
                """);

            migrationBuilder.CreateIndex(
                name: "ux_hall_rental_requests_live_window",
                schema: "leasing",
                table: "hall_rental_requests",
                columns: new[] { "tenant_id", "hall_id", "requester_actor_id", "window_start_utc", "window_end_utc" },
                unique: true,
                filter: "status IN (0, 1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_hall_rental_requests_live_window",
                schema: "leasing",
                table: "hall_rental_requests");
        }
    }
}
