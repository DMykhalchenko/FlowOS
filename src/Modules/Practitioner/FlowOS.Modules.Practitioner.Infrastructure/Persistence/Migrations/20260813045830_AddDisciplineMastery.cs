using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDisciplineMastery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "discipline_masteries",
                schema: "practitioner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discipline_masteries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "discipline_mastery_counted_occurrences",
                schema: "practitioner",
                columns: table => new
                {
                    occurrence_ref = table.Column<Guid>(type: "uuid", nullable: false),
                    discipline_mastery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    discipline_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    counted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discipline_mastery_counted_occurrences", x => new { x.discipline_mastery_id, x.occurrence_ref });
                    table.ForeignKey(
                        name: "FK_discipline_mastery_counted_occurrences_discipline_masteries~",
                        column: x => x.discipline_mastery_id,
                        principalSchema: "practitioner",
                        principalTable: "discipline_masteries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "discipline_mastery_units",
                schema: "practitioner",
                columns: table => new
                {
                    discipline_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    discipline_mastery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    units = table.Column<int>(type: "integer", nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_incremented_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discipline_mastery_units", x => new { x.discipline_mastery_id, x.discipline_name });
                    table.ForeignKey(
                        name: "FK_discipline_mastery_units_discipline_masteries_discipline_ma~",
                        column: x => x.discipline_mastery_id,
                        principalSchema: "practitioner",
                        principalTable: "discipline_masteries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_discipline_masteries_actor_id",
                schema: "practitioner",
                table: "discipline_masteries",
                column: "actor_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "discipline_mastery_counted_occurrences",
                schema: "practitioner");

            migrationBuilder.DropTable(
                name: "discipline_mastery_units",
                schema: "practitioner");

            migrationBuilder.DropTable(
                name: "discipline_masteries",
                schema: "practitioner");
        }
    }
}
