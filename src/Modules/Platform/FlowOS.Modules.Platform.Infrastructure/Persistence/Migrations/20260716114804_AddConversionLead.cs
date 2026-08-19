// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConversionLead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "conversion_leads",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    city = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    discipline = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    attribution = table.Column<string>(type: "jsonb", nullable: true),
                    submitted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conversion_leads", x => x.id);
                });

            // (email, city) dedupe backstop — FUNCTIONAL unique index on lower(city) so it is
            // case-insensitive, matching the handler's case-insensitive dedupe check ("Kyiv" == "kyiv").
            // Raw SQL because a lower(city) expression index cannot be expressed in the EF fluent API, so it
            // lives here rather than in the model/snapshot. email is already stored lower-cased (Email VO).
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX uq_conversion_leads_email_city " +
                "ON platform.conversion_leads (email, lower(city));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "conversion_leads",
                schema: "platform");
        }
    }
}
