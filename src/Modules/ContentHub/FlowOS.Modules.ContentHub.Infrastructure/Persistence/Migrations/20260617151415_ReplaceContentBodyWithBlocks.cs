// SPDX-License-Identifier: Apache-2.0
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

            // C10: convert existing single-blob rows to a RichText block.
            // Idempotent guard prevents duplicate blocks on re-run.
            migrationBuilder.Sql(@"
                INSERT INTO content_hub.content_blocks (id, ""order"", block_type, rich_text, content_page_id)
                SELECT gen_random_uuid(), 1, 'RichText', body, id
                FROM content_hub.content_pages
                WHERE body IS NOT NULL
                  AND TRIM(body) <> ''
                  AND NOT EXISTS (
                      SELECT 1 FROM content_hub.content_blocks cb
                      WHERE cb.content_page_id = content_hub.content_pages.id
                  );
            ");

            migrationBuilder.DropColumn(
                name: "body",
                schema: "content_hub",
                table: "content_pages");

            migrationBuilder.DropColumn(
                name: "body_format",
                schema: "content_hub",
                table: "content_pages");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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

            // Best-effort restore: recover content from the first RichText block per page.
            migrationBuilder.Sql(@"
                UPDATE content_hub.content_pages cp
                SET body = COALESCE((
                    SELECT cb.rich_text
                    FROM content_hub.content_blocks cb
                    WHERE cb.content_page_id = cp.id
                      AND cb.block_type = 'RichText'
                      AND cb.""order"" = 1
                    LIMIT 1
                ), ''),
                body_format = 'Markdown';
            ");

            migrationBuilder.DropTable(
                name: "content_blocks",
                schema: "content_hub");
        }
    }
}
