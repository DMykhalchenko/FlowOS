// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantSocialLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "social_links",
                schema: "platform",
                table: "tenants",
                type: "jsonb",
                nullable: false,
                // '[]'::jsonb, not "" — an empty string is not valid JSON, and Postgres rejects the
                // default outright when the column is backfilled onto existing rows. Same shape
                // PractitionerProfile's own social_links migration (#5514) uses.
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "social_links",
                schema: "platform",
                table: "tenants");
        }
    }
}
