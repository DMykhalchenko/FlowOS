// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActionItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "action_items",
                schema: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recipient_ref = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    subject_kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deadline_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    visible_from_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    class_starts_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_action_items", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_action_items_open_deadline",
                schema: "notifications",
                table: "action_items",
                column: "deadline_utc",
                filter: "status = 0 AND deadline_utc IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_action_items_recipient_status",
                schema: "notifications",
                table: "action_items",
                columns: new[] { "recipient_ref", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_action_items_recipient_type_subject",
                schema: "notifications",
                table: "action_items",
                columns: new[] { "tenant_id", "recipient_ref", "type", "subject_kind", "subject_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "action_items",
                schema: "notifications");
        }
    }
}
