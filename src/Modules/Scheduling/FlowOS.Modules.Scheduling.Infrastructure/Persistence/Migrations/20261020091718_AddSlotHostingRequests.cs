// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSlotHostingRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "organising_teacher_actor_id",
                schema: "scheduling",
                table: "schedule_slots",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "slot_hosting_requests",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requester_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    discipline = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    price_kopecks = table.Column<long>(type: "bigint", nullable: true),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    cover_image_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    event_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    meeting_link = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    by_invitation = table.Column<bool>(type: "boolean", nullable: false),
                    response_deadline_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_slot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    reason_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    payment_timing = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    trial_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    trial_percent = table.Column<byte>(type: "smallint", nullable: false),
                    proposed_end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    proposed_start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_slot_hosting_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_slot_hosting_requests_requester",
                schema: "scheduling",
                table: "slot_hosting_requests",
                column: "requester_actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_slot_hosting_requests_tenant_id",
                schema: "scheduling",
                table: "slot_hosting_requests",
                column: "tenant_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "slot_hosting_requests",
                schema: "scheduling");

            migrationBuilder.DropColumn(
                name: "organising_teacher_actor_id",
                schema: "scheduling",
                table: "schedule_slots");
        }
    }
}
