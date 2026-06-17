using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReplaceContentBodyWithBlocks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "body",
                schema: "content_hub",
                table: "content_pages");

            migrationBuilder.DropColumn(
                name: "body_format",
                schema: "content_hub",
                table: "content_pages");

            migrationBuilder.CreateTable(
                name: "content_blocks",
                schema: "content_hub",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false),
                    block_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    heading = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    rich_text = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: true),
                    cta = table.Column<string>(type: "character varying(2201)", maxLength: 2201, nullable: true),
                    embed = table.Column<string>(type: "character varying(2500)", maxLength: 2500, nullable: true),
                    content_page_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_content_blocks", x => x.id);
                    table.ForeignKey(
                        name: "FK_content_blocks_content_pages_content_page_id",
                        column: x => x.content_page_id,
                        principalSchema: "content_hub",
                        principalTable: "content_pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_content_blocks_page_id",
                schema: "content_hub",
                table: "content_blocks",
                column: "content_page_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "content_blocks",
                schema: "content_hub");

            migrationBuilder.AddColumn<string>(
                name: "body",
                schema: "content_hub",
                table: "content_pages",
                type: "character varying(100000)",
                maxLength: 100000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "body_format",
                schema: "content_hub",
                table: "content_pages",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");
        }
    }
}
