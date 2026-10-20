// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HybridClassFormat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_schedule_slots_online_link",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.AddCheckConstraint(
                name: "ck_schedule_slots_online_link",
                schema: "scheduling",
                table: "schedule_slots",
                sql: "(format IN ('Online', 'Hybrid')) = (meeting_link IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_schedule_slots_online_link",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.AddCheckConstraint(
                name: "ck_schedule_slots_online_link",
                schema: "scheduling",
                table: "schedule_slots",
                sql: "(format = 'Online') = (meeting_link IS NOT NULL)");
        }
    }
}
