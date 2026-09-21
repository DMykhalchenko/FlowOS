// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    // #5981 — the row version on feedback_submissions is PostgreSQL's own `xmin` SYSTEM column, which already
    // exists on every table. The scaffolded Up/Down also did `AddColumn<uint>(name: "xmin", ...)`, which is wrong
    // (it targets a reserved system-column name and fails against the real database); it is removed here and
    // the token lives only in the model snapshot. Same handling as AddTelegramLinkCodeConcurrencyToken (#2591).
    /// <inheritdoc />
    public partial class AddFeedbackSubmissionStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resolved_at_utc",
                schema: "platform",
                table: "feedback_submissions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "resolved_by",
                schema: "platform",
                table: "feedback_submissions",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                schema: "platform",
                table: "feedback_submissions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "New");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "resolved_at_utc",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "resolved_by",
                schema: "platform",
                table: "feedback_submissions");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "platform",
                table: "feedback_submissions");
        }
    }
}
