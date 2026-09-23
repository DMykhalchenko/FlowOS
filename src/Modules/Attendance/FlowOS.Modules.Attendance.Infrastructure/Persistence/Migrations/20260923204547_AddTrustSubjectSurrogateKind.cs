// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTrustSubjectSurrogateKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "subject_kind",
                schema: "attendance",
                table: "occurrence_parts",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            // DEC-057 — before this column existed, every persisted Subject was necessarily a platform
            // actor (the surrogate factory did not exist yet), so the honest backfill is unconditional
            // for every row that HAS a subject. Stays NULL wherever subject is NULL (a Pending or
            // NotFulfilled part with nobody recorded), mirroring EF's nullable-complex-type contract:
            // a complex value's member columns are null together, or none of them are.
            migrationBuilder.Sql(
                """
                UPDATE attendance.occurrence_parts
                SET subject_kind = 'PlatformActor'
                WHERE subject IS NOT NULL AND subject_kind IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "subject_kind",
                schema: "attendance",
                table: "occurrence_parts");
        }
    }
}
