// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropRecurringSchedules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DEC-168 — no screen or worker ever created a template (only the demo seed did), so the table
            // holds no tenant data worth keeping; recurring classes are slots sharing a recurrence group.
            migrationBuilder.DropTable(
                name: "recurring_schedules",
                schema: "scheduling");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recurring_schedules",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    day_of_week = table.Column<int>(type: "integer", nullable: false),
                    discipline = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    duration = table.Column<TimeSpan>(type: "interval", nullable: false),
                    format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "InPerson"),
                    hall_id = table.Column<Guid>(type: "uuid", nullable: true),
                    instructor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    meeting_link = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    start_time = table.Column<TimeSpan>(type: "interval", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recurring_schedules", x => x.id);
                    table.CheckConstraint("ck_recurring_schedules_online_hall", "(format = 'Online') = (hall_id IS NULL)");
                    table.CheckConstraint("ck_recurring_schedules_online_link", "(format = 'Online') = (meeting_link IS NOT NULL)");
                });

            migrationBuilder.CreateIndex(
                name: "ix_recurring_schedules_tenant_id",
                schema: "scheduling",
                table: "recurring_schedules",
                column: "tenant_id");
        }
    }
}
