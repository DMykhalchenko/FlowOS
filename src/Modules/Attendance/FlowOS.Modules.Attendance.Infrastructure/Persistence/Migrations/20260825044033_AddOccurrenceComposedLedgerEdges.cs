// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOccurrenceComposedLedgerEdges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "occurrence_composed_ledger_edges",
                schema: "attendance",
                columns: table => new
                {
                    occurrence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    from_subject = table.Column<Guid>(type: "uuid", nullable: false),
                    to_subject = table.Column<Guid>(type: "uuid", nullable: false),
                    edge_kind = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_occurrence_composed_ledger_edges", x => new { x.occurrence_id, x.Id });
                    table.ForeignKey(
                        name: "FK_occurrence_composed_ledger_edges_act_occurrences_occurrence~",
                        column: x => x.occurrence_id,
                        principalSchema: "attendance",
                        principalTable: "act_occurrences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "occurrence_composed_ledger_edges",
                schema: "attendance");
        }
    }
}
