// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionInterestRequestSeekShape : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expires_at",
                schema: "relationships",
                table: "session_interest_requests",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "level",
                schema: "relationships",
                table: "session_interest_requests",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "place_city",
                schema: "relationships",
                table: "session_interest_requests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "place_district",
                schema: "relationships",
                table: "session_interest_requests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "when_days",
                schema: "relationships",
                table: "session_interest_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "when_parts",
                schema: "relationships",
                table: "session_interest_requests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "when_time",
                schema: "relationships",
                table: "session_interest_requests",
                type: "time without time zone",
                nullable: true);

            // #12147 layer 2a — every stored request gets its «Коли» from the instant it was sent for, read in Europe/Kyiv (the
            // zone StudioTime shows it in, Tenant.DefaultTimeZoneId): one day as its bit (ISODOW 1 = Monday = 1 … 7 = Sunday = 64)
            // and the time to the minute. Its expiry is the rule layer 1 shipped: 30 days after it was sent.
            migrationBuilder.Sql("""
                UPDATE relationships.session_interest_requests
                SET expires_at = requested_at + interval '30 days',
                    when_days = 1 << (EXTRACT(ISODOW FROM (window_starts_at AT TIME ZONE 'Europe/Kyiv'))::int - 1),
                    when_parts = 0,
                    when_time = date_trunc('minute', window_starts_at AT TIME ZONE 'Europe/Kyiv')::time;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "expires_at",
                schema: "relationships",
                table: "session_interest_requests");

            migrationBuilder.DropColumn(
                name: "level",
                schema: "relationships",
                table: "session_interest_requests");

            migrationBuilder.DropColumn(
                name: "place_city",
                schema: "relationships",
                table: "session_interest_requests");

            migrationBuilder.DropColumn(
                name: "place_district",
                schema: "relationships",
                table: "session_interest_requests");

            migrationBuilder.DropColumn(
                name: "when_days",
                schema: "relationships",
                table: "session_interest_requests");

            migrationBuilder.DropColumn(
                name: "when_parts",
                schema: "relationships",
                table: "session_interest_requests");

            migrationBuilder.DropColumn(
                name: "when_time",
                schema: "relationships",
                table: "session_interest_requests");
        }
    }
}
