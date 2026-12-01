// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence.Migrations.Platform
{
    /// <inheritdoc />
    public partial class AddLegalChangeSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "change_summary",
                schema: "content_hub",
                table: "legal_document_translations",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "change_summary",
                schema: "content_hub",
                table: "legal_document_translations");
        }
    }
}
