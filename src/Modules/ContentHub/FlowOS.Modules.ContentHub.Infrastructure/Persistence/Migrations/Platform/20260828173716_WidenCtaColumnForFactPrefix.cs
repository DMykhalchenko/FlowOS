// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence.Migrations.Platform
{
    /// <inheritdoc />
    public partial class WidenCtaColumnForFactPrefix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "cta",
                schema: "content_hub",
                table: "platform_content_blocks",
                type: "character varying(2210)",
                maxLength: 2210,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2201)",
                oldMaxLength: 2201,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "cta",
                schema: "content_hub",
                table: "platform_content_blocks",
                type: "character varying(2201)",
                maxLength: 2201,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2210)",
                oldMaxLength: 2210,
                oldNullable: true);
        }
    }
}
