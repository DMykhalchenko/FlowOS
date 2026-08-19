// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpaceDisciplinesAndRecurringHall : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "hall_id",
                schema: "scheduling",
                table: "recurring_schedules",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "disciplines_welcomed",
                schema: "scheduling",
                table: "halls",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "hall_id",
                schema: "scheduling",
                table: "recurring_schedules");

            migrationBuilder.DropColumn(
                name: "disciplines_welcomed",
                schema: "scheduling",
                table: "halls");
        }
    }
}
