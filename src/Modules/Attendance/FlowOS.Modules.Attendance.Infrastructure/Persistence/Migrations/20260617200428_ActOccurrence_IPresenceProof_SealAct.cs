// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ActOccurrence_IPresenceProof_SealAct : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "act_occurrences",
                schema: "attendance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    sealed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_act_occurrences", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "occurrence_parts",
                schema: "attendance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<int>(type: "integer", nullable: false),
                    subject = table.Column<Guid>(type: "uuid", nullable: true),
                    fulfilment = table.Column<int>(type: "integer", nullable: false),
                    commit_kind = table.Column<int>(type: "integer", nullable: false),
                    recorded_by = table.Column<Guid>(type: "uuid", nullable: false),
                    occurrence_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_occurrence_parts", x => x.id);
                    table.ForeignKey(
                        name: "FK_occurrence_parts_act_occurrences_occurrence_id",
                        column: x => x.occurrence_id,
                        principalSchema: "attendance",
                        principalTable: "act_occurrences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_act_occurrences_tenant_id",
                schema: "attendance",
                table: "act_occurrences",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "uq_act_occurrences_tenant_slot",
                schema: "attendance",
                table: "act_occurrences",
                columns: new[] { "tenant_id", "slot_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_occurrence_parts_occurrence_id",
                schema: "attendance",
                table: "occurrence_parts",
                column: "occurrence_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "occurrence_parts",
                schema: "attendance");

            migrationBuilder.DropTable(
                name: "act_occurrences",
                schema: "attendance");
        }
    }
}
