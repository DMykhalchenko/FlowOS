// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropTenantDefaultGalleryRef : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // D52-P7(3), DEC-177: the gallery is an ordered list whose FIRST photo is the cover, so the designated default is a second source of the same
            // truth. Before the column goes, a designated photo that is in the gallery is moved to the front; one that is not in it (a stale ref) is dropped
            // with the column. The gallery jsonb is a JSON array of media keys; `- text` removes the matching element, `||` concatenates arrays.
            migrationBuilder.Sql(@"
UPDATE platform.tenants
SET gallery = jsonb_build_array(default_gallery_ref) || (gallery - default_gallery_ref)
WHERE default_gallery_ref IS NOT NULL
  AND jsonb_typeof(gallery) = 'array'
  AND jsonb_exists(gallery, default_gallery_ref);");

            migrationBuilder.DropColumn(
                name: "default_gallery_ref",
                schema: "platform",
                table: "tenants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The designation is not restored: the cover is the first photo, which is what the former default became.
            migrationBuilder.AddColumn<string>(
                name: "default_gallery_ref",
                schema: "platform",
                table: "tenants",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);
        }
    }
}
