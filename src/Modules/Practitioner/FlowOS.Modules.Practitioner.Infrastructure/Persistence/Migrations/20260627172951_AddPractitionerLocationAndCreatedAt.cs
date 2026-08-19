// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerLocationAndCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at_utc",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "timestamp with time zone",
                nullable: false,
                // Sane backfill for pre-existing rows; the domain always supplies CreatedAtUtc on insert.
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<string>(
                name: "location",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "created_at_utc",
                schema: "practitioner",
                table: "practitioner_profiles");

            migrationBuilder.DropColumn(
                name: "location",
                schema: "practitioner",
                table: "practitioner_profiles");
        }
    }
}
