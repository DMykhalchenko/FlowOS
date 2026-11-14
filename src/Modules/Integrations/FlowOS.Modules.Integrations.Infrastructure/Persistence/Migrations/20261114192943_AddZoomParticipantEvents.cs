// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddZoomParticipantEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "zoom_participant_events",
                schema: "integrations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    meeting_id = table.Column<long>(type: "bigint", nullable: false),
                    meeting_uuid = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    participant_uuid = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    registrant_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_zoom_participant_events", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_zoom_participant_events_actor_id",
                schema: "integrations",
                table: "zoom_participant_events",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_zoom_participant_events_meeting_id",
                schema: "integrations",
                table: "zoom_participant_events",
                column: "meeting_id");

            migrationBuilder.CreateIndex(
                name: "uq_zoom_participant_events_event_key",
                schema: "integrations",
                table: "zoom_participant_events",
                column: "event_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "zoom_participant_events",
                schema: "integrations");
        }
    }
}
