// SPDX-License-Identifier: Apache-2.0
using System;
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
            // Postgres's implicit uuid -> varchar cast (USING subject::text) preserves every existing
            // row's raw Guid text with no prefix — before this column existed, every persisted subject
            // was necessarily a platform actor (the surrogate factory did not exist yet), so the honest
            // backfill is unconditional for every row that has no "Kind:" prefix yet.
            migrationBuilder.AlterColumn<string>(
                name: "subject",
                schema: "attendance",
                table: "occurrence_parts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.Sql(
                """
                UPDATE attendance.occurrence_parts
                SET subject = 'PlatformActor:' || subject
                WHERE subject IS NOT NULL AND subject NOT LIKE '%:%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE attendance.occurrence_parts
                SET subject = split_part(subject, ':', 2)
                WHERE subject IS NOT NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "subject",
                schema: "attendance",
                table: "occurrence_parts",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);
        }
    }
}
