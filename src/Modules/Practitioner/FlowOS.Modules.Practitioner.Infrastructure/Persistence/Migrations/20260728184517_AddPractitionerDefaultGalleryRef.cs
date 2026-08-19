// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPractitionerDefaultGalleryRef : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "default_gallery_ref",
                schema: "practitioner",
                table: "practitioner_profiles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "default_gallery_ref",
                schema: "practitioner",
                table: "practitioner_profiles");
        }
    }
}
