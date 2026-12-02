// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence.Migrations.Platform
{
    /// <inheritdoc />
    public partial class AddLegalAnnouncedIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "uq_legal_documents_kind_announced",
                schema: "content_hub",
                table: "legal_documents",
                columns: new[] { "kind", "status" },
                unique: true,
                filter: "status = 'Announced'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_legal_documents_kind_announced",
                schema: "content_hub",
                table: "legal_documents");
        }
    }
}
