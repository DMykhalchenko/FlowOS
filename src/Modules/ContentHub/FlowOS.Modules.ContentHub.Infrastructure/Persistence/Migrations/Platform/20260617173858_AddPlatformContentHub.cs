// SPDX-License-Identifier: Apache-2.0
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.ContentHub.Infrastructure.Persistence.Migrations.Platform
{
    /// <inheritdoc />
    public partial class AddPlatformContentHub : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "content_hub");

            migrationBuilder.CreateTable(
                name: "platform_content_pages",
                schema: "content_hub",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    slug = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    seo_meta_description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    seo_meta_title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    seo_og_image_url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_content_pages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "platform_content_blocks",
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
                    platform_content_page_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_platform_content_blocks", x => x.id);
                    table.ForeignKey(
                        name: "FK_platform_content_blocks_platform_content_pages_platform_con~",
                        column: x => x.platform_content_page_id,
                        principalSchema: "content_hub",
                        principalTable: "platform_content_pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_platform_content_blocks_page_id",
                schema: "content_hub",
                table: "platform_content_blocks",
                column: "platform_content_page_id");

            migrationBuilder.CreateIndex(
                name: "ix_platform_content_pages_actor_status",
                schema: "content_hub",
                table: "platform_content_pages",
                columns: new[] { "actor_id", "status" });

            migrationBuilder.CreateIndex(
                name: "uq_platform_content_pages_actor_slug",
                schema: "content_hub",
                table: "platform_content_pages",
                columns: new[] { "actor_id", "slug" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "platform_content_blocks",
                schema: "content_hub");

            migrationBuilder.DropTable(
                name: "platform_content_pages",
                schema: "content_hub");
        }
    }
}
