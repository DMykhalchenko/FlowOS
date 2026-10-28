// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActOccurrenceMovedOutcome : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences");

            migrationBuilder.CreateIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences",
                columns: new[] { "tenant_id", "slot_id" },
                unique: true,
                filter: "status <> 4")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences");

            migrationBuilder.CreateIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences",
                columns: new[] { "tenant_id", "slot_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }
    }
}
