// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConversionLeadResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resolved_at_utc",
                schema: "platform",
                table: "conversion_leads",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "resolved_by",
                schema: "platform",
                table: "conversion_leads",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                schema: "platform",
                table: "conversion_leads",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Unanswered");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "resolved_at_utc",
                schema: "platform",
                table: "conversion_leads");

            migrationBuilder.DropColumn(
                name: "resolved_by",
                schema: "platform",
                table: "conversion_leads");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "platform",
                table: "conversion_leads");
        }
    }
}
