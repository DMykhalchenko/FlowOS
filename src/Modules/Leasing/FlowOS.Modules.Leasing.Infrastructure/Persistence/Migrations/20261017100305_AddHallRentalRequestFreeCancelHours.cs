// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHallRentalRequestFreeCancelHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "free_cancel_hours",
                schema: "leasing",
                table: "hall_rental_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // A request made before the snapshot existed was judged by the terms in force at its cancellation; the closest honest
            // value is the hall's terms now, else the studio's default row, else the 24 hours the handler used to assume.
            migrationBuilder.Sql(@"
                UPDATE leasing.hall_rental_requests r
                SET free_cancel_hours = COALESCE(
                    (SELECT t.free_cancel_hours FROM leasing.rental_terms t WHERE t.tenant_id = r.tenant_id AND t.hall_id = r.hall_id),
                    (SELECT t.free_cancel_hours FROM leasing.rental_terms t WHERE t.tenant_id = r.tenant_id AND t.hall_id IS NULL),
                    24);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "free_cancel_hours",
                schema: "leasing",
                table: "hall_rental_requests");
        }
    }
}
