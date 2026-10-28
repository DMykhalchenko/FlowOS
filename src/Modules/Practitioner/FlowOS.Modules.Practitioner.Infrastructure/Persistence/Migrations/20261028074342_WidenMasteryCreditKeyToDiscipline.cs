// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WidenMasteryCreditKeyToDiscipline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_mastery_occurrence_credits_actor_occurrence",
                schema: "practitioner",
                table: "mastery_occurrence_credits");

            migrationBuilder.AddColumn<string>(
                name: "discipline_key",
                schema: "practitioner",
                table: "mastery_occurrence_credits",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            // DEC-384 / #7345 — every credit that exists was made for ONE practice of its occurrence. Its key is the practice folded the way the application folds it
            // (trimmed, lower-case), so a redelivery of an old occurrence still finds its credit and does not count twice. Disciplines are taxonomy slugs (ASCII).
            migrationBuilder.Sql(
                "UPDATE practitioner.mastery_occurrence_credits SET discipline_key = lower(btrim(discipline_name));");

            migrationBuilder.CreateIndex(
                name: "ix_mastery_occurrence_credits_actor_occurrence_discipline",
                schema: "practitioner",
                table: "mastery_occurrence_credits",
                columns: new[] { "actor_id", "occurrence_ref", "discipline_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_mastery_occurrence_credits_actor_occurrence_discipline",
                schema: "practitioner",
                table: "mastery_occurrence_credits");

            migrationBuilder.DropColumn(
                name: "discipline_key",
                schema: "practitioner",
                table: "mastery_occurrence_credits");

            migrationBuilder.CreateIndex(
                name: "ix_mastery_occurrence_credits_actor_occurrence",
                schema: "practitioner",
                table: "mastery_occurrence_credits",
                columns: new[] { "actor_id", "occurrence_ref" },
                unique: true);
        }
    }
}
