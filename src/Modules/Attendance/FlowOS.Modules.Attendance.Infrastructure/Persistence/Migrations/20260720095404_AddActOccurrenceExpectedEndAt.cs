// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActOccurrenceExpectedEndAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #3087 — added nullable first, BACKFILLED, then made required. The generated default was
            // DateTimeOffset.MinValue, which would have told every occurrence already in the database that
            // its class ended in the year 1 — and `IsClosing(now)` would then be true for all of them
            // forever. A wrong value that every read trusts is worse than a missing one.
            //
            // opened_at is the honest backfill: every existing row was opened by a host at roster time, so
            // it is the closest thing history holds to "the class was over". It is an approximation, and it
            // applies only to rows written before this column existed.
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expected_end_at",
                schema: "attendance",
                table: "act_occurrences",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE attendance.act_occurrences
                SET expected_end_at = opened_at
                WHERE expected_end_at IS NULL;
                """);

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "expected_end_at",
                schema: "attendance",
                table: "act_occurrences",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "expected_end_at",
                schema: "attendance",
                table: "act_occurrences");
        }
    }
}
