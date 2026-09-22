// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FeedbackAndConversionResolvedByActorId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #6022 — resolved_by used to hold Identity.Name (a phone number for a phone-keyed account,
            // or an email), never a PlatformActorId. None of that free text can be recovered into an
            // actor id, so it is blanked here — an explicit, recorded decision (DEC-137 §7 forbids a raw
            // phone/email in an operator-attributed field anyway) rather than a silent cast failure. A
            // value that already IS a well-formed UUID (there should be none pre-#6022, but the check is
            // the honest way to say so rather than assuming it) survives the blank and converts below.
            migrationBuilder.Sql(
                """
                UPDATE platform.feedback_submissions
                SET resolved_by = NULL
                WHERE resolved_by IS NOT NULL
                  AND resolved_by !~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$';
                """);
            migrationBuilder.Sql(
                """
                UPDATE platform.conversion_leads
                SET resolved_by = NULL
                WHERE resolved_by IS NOT NULL
                  AND resolved_by !~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$';
                """);

            // Postgres has no implicit or assignment cast from character varying to uuid (42804), so the
            // plain AlterColumn EF would otherwise generate here (no USING clause) fails even though every
            // remaining value is now a well-formed UUID string by construction (blanked above otherwise).
            // Raw SQL with an explicit USING replaces it outright — this IS the column-type change, not a
            // supplement to a separate AlterColumn call.
            migrationBuilder.Sql(
                """
                ALTER TABLE platform.feedback_submissions
                ALTER COLUMN resolved_by TYPE uuid USING resolved_by::uuid;
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE platform.conversion_leads
                ALTER COLUMN resolved_by TYPE uuid USING resolved_by::uuid;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "resolved_by",
                schema: "platform",
                table: "feedback_submissions",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "resolved_by",
                schema: "platform",
                table: "conversion_leads",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
