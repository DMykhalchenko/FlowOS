// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowStudioLessCalendarSyncRecord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_practitioner_calendar_sync_records_integration_tenant_session",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateIndex(
                name: "ix_practitioner_calendar_sync_records_integration_tenant_session",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records",
                columns: new[] { "practitioner_integration_id", "tenant_id", "session_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_practitioner_calendar_sync_records_integration_tenant_session",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_practitioner_calendar_sync_records_integration_tenant_session",
                schema: "practitioner",
                table: "practitioner_calendar_sync_records",
                columns: new[] { "practitioner_integration_id", "tenant_id", "session_id" },
                unique: true);
        }
    }
}
