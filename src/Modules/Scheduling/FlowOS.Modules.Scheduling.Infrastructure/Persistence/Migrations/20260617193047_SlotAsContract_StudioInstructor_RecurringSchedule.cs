// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SlotAsContract_StudioInstructor_RecurringSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "instructor_id",
                schema: "scheduling",
                table: "schedule_slots",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "recurrence_group_id",
                schema: "scheduling",
                table: "schedule_slots",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "recurring_schedules",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    instructor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    day_of_week = table.Column<int>(type: "integer", nullable: false),
                    start_time = table.Column<TimeSpan>(type: "interval", nullable: false),
                    duration = table.Column<TimeSpan>(type: "interval", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recurring_schedules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "studio_instructors",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    linked_actor_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_studio_instructors", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_recurring_schedules_tenant_id",
                schema: "scheduling",
                table: "recurring_schedules",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_studio_instructors_tenant_id",
                schema: "scheduling",
                table: "studio_instructors",
                column: "tenant_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recurring_schedules",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "studio_instructors",
                schema: "scheduling");

            migrationBuilder.DropColumn(
                name: "instructor_id",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "recurrence_group_id",
                schema: "scheduling",
                table: "schedule_slots");
        }
    }
}
