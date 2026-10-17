// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MakeNotificationRequestTenantNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_notification_requests_inapp_correlation",
                schema: "notifications",
                table: "notification_requests");

            migrationBuilder.DropIndex(
                name: "ux_notification_requests_pending_correlation",
                schema: "notifications",
                table: "notification_requests");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "notifications",
                table: "notification_requests",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.CreateIndex(
                name: "ux_notification_requests_inapp_correlation",
                schema: "notifications",
                table: "notification_requests",
                columns: new[] { "tenant_id", "recipient_ref", "correlation_key", "template_key" },
                unique: true,
                filter: "channel = 4")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ux_notification_requests_pending_correlation",
                schema: "notifications",
                table: "notification_requests",
                columns: new[] { "tenant_id", "recipient_ref", "correlation_key", "channel", "template_key" },
                unique: true,
                filter: "status = 1")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // DEC-366 — a request with no studio may exist after this migration. Forcing tenant_id back to NOT NULL with a zero-Guid default would
            // silently file such a row under a tenant that does not exist; refuse instead (the lesson of MakeActOccurrenceTenantNullable).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM notifications.notification_requests WHERE tenant_id IS NULL) THEN
                        RAISE EXCEPTION 'notifications.notification_requests holds studio-less rows (tenant_id IS NULL); this migration cannot be rolled back';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "ux_notification_requests_inapp_correlation",
                schema: "notifications",
                table: "notification_requests");

            migrationBuilder.DropIndex(
                name: "ux_notification_requests_pending_correlation",
                schema: "notifications",
                table: "notification_requests");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                schema: "notifications",
                table: "notification_requests",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_notification_requests_inapp_correlation",
                schema: "notifications",
                table: "notification_requests",
                columns: new[] { "tenant_id", "recipient_ref", "correlation_key", "template_key" },
                unique: true,
                filter: "channel = 4");

            migrationBuilder.CreateIndex(
                name: "ux_notification_requests_pending_correlation",
                schema: "notifications",
                table: "notification_requests",
                columns: new[] { "tenant_id", "recipient_ref", "correlation_key", "channel", "template_key" },
                unique: true,
                filter: "status = 1");
        }
    }
}
