// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropPractitionerDefaultGalleryRef : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // D52-P7 (DEC-177): the gallery's order is the only source of the cover, so a photo the practitioner had designated as
            // the default moves to position 0 BEFORE the column that named it goes. A designation that no longer matches a photo
            // (removed since) is left out; the order of the others is kept.
            migrationBuilder.Sql(@"
UPDATE practitioner.practitioner_profiles p
SET gallery = jsonb_build_array(p.default_gallery_ref) || COALESCE(
    (SELECT jsonb_agg(t.e ORDER BY t.ord)
     FROM jsonb_array_elements(p.gallery) WITH ORDINALITY AS t(e, ord)
     WHERE t.e <> to_jsonb(p.default_gallery_ref)), '[]'::jsonb)
WHERE p.default_gallery_ref IS NOT NULL
  AND p.gallery @> to_jsonb(p.default_gallery_ref);");

            migrationBuilder.DropColumn(
                name: "default_gallery_ref",
                schema: "practitioner",
                table: "practitioner_profiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "default_gallery_ref",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            // The designation is gone for good; the first photo is what the cover was, so it is the honest value to restore.
            migrationBuilder.Sql(@"
UPDATE practitioner.practitioner_profiles
SET default_gallery_ref = gallery->>0
WHERE jsonb_array_length(gallery) > 0;");
        }
    }
}
