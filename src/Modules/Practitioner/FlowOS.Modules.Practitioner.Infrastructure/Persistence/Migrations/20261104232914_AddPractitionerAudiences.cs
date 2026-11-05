// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerAudiences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "audiences",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "jsonb",
                nullable: false,
                // '[]'::jsonb, not "" — an empty string is not valid JSON and Postgres rejects it on backfill (same as social_links).
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "audiences",
                schema: "practitioner",
                table: "practitioner_profiles");
        }
    }
}
