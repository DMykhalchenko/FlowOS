// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImageGalleryBlocks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "gallery_items",
                schema: "content_hub",
                table: "content_blocks",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "image",
                schema: "content_hub",
                table: "content_blocks",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "gallery_items",
                schema: "content_hub",
                table: "content_blocks");

            migrationBuilder.DropColumn(
                name: "image",
                schema: "content_hub",
                table: "content_blocks");
        }
    }
}
