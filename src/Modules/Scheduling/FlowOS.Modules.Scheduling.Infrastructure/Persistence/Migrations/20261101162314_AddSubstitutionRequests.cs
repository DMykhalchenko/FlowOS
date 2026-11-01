// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubstitutionRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "leader_replaced_at_utc",
                schema: "scheduling",
                table: "schedule_slots",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "original_leader_id",
                schema: "scheduling",
                table: "schedule_slots",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "substitution_requests",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    recurrence_group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    new_leader_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    response_deadline_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_substitution_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_substitution_requests_requested_actor",
                schema: "scheduling",
                table: "substitution_requests",
                column: "requested_actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_substitution_requests_slot_status",
                schema: "scheduling",
                table: "substitution_requests",
                columns: new[] { "slot_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_substitution_requests_tenant_id",
                schema: "scheduling",
                table: "substitution_requests",
                column: "tenant_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "substitution_requests",
                schema: "scheduling");

            migrationBuilder.DropColumn(
                name: "leader_replaced_at_utc",
                schema: "scheduling",
                table: "schedule_slots");

            migrationBuilder.DropColumn(
                name: "original_leader_id",
                schema: "scheduling",
                table: "schedule_slots");
        }
    }
}
