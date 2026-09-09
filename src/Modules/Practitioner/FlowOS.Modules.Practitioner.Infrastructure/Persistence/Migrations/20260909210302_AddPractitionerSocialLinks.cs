// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerSocialLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "social_links",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "jsonb",
                nullable: false,
                // '[]'::jsonb, not "" — an empty string is not valid JSON, and Postgres rejects the
                // default outright when the column is backfilled onto existing rows. Same shape the
                // gallery and disciplines columns on this table already use.
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "social_links",
                schema: "practitioner",
                table: "practitioner_profiles");
        }
    }
}
