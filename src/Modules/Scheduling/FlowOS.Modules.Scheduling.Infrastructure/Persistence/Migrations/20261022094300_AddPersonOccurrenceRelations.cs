// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPersonOccurrenceRelations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "person_occurrence_relations",
                schema: "scheduling",
                columns: table => new
                {
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    flags = table.Column<int>(type: "integer", nullable: false),
                    start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_person_occurrence_relations", x => new { x.actor_id, x.slot_id });
                });

            migrationBuilder.CreateIndex(
                name: "ix_person_occurrence_relations_actor_start",
                schema: "scheduling",
                table: "person_occurrence_relations",
                columns: new[] { "actor_id", "start_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_person_occurrence_relations_slot_id",
                schema: "scheduling",
                table: "person_occurrence_relations",
                column: "slot_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "person_occurrence_relations",
                schema: "scheduling");
        }
    }
}
