// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MakeActOccurrenceTenantNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "attendance",
                table: "act_occurrences",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences",
                columns: new[] { "tenant_id", "slot_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "attendance",
                table: "act_occurrences",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences",
                columns: new[] { "tenant_id", "slot_id" },
                unique: true);
        }
    }
}
